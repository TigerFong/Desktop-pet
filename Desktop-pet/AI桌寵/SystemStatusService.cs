using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using Microsoft.VisualBasic.Devices;

namespace SmartDesktopPet
{
    public class DriveStatus
    {
        public string Name { get; set; } = "";
        public string Label { get; set; } = "";
        public ulong TotalBytes { get; set; }
        public ulong UsedBytes { get; set; }
        public double UsagePercent { get; set; }
    }

    public class SystemStatusSnapshot
    {
        public float CpuUsagePercent { get; set; }
        public ulong MemoryTotalBytes { get; set; }
        public ulong MemoryUsedBytes { get; set; }
        public double MemoryUsagePercent => MemoryTotalBytes == 0 ? 0 : (double)MemoryUsedBytes / MemoryTotalBytes * 100.0;
        public float? GpuUsagePercent { get; set; }
        public ulong? GpuMemoryUsedBytes { get; set; }
        public double NetworkDownBytesPerSec { get; set; }
        public double NetworkUpBytesPerSec { get; set; }
        public List<DriveStatus> Drives { get; set; } = new List<DriveStatus>();
        public DateTime SampledAt { get; set; } = DateTime.Now;
    }

    /// <summary>
    /// 采集 CPU、内存、GPU、磁盘与网速等系统状态。建议每 1 秒采样一次。
    /// </summary>
    public class SystemStatusService : IDisposable
    {
        private readonly object _lock = new();
        private PerformanceCounter? _cpuCounter;

        private bool _gpuCategoryChecked;
        private bool _gpuCategoryExists;
        private readonly Dictionary<string, PerformanceCounter> _gpuEngineCounters = new();
        private DateTime _lastGpuRefresh = DateTime.MinValue;

        private readonly Dictionary<string, PerformanceCounter> _gpuMemoryCounters = new();
        private DateTime _lastGpuMemoryRefresh = DateTime.MinValue;

        private readonly Dictionary<string, (long Received, long Sent)> _netPrev = new();
        private DateTime _netPrevTime = DateTime.MinValue;

        private bool _disposed;

        public SystemStatusService()
        {
            try
            {
                _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total", true);
                _cpuCounter.NextValue(); // 第一次取样只用于初始化
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[系统状态] CPU 计数器初始化失败: {ex.Message}");
                _cpuCounter = null;
            }
        }

        public SystemStatusSnapshot Sample()
        {
            lock (_lock)
            {
                var snapshot = new SystemStatusSnapshot { SampledAt = DateTime.Now };
                snapshot.CpuUsagePercent = SampleCpu();
                SampleMemory(snapshot);
                SampleGpu(snapshot);
                SampleNetwork(snapshot);
                SampleDrives(snapshot);
                return snapshot;
            }
        }

        private float SampleCpu()
        {
            if (_cpuCounter == null) return 0f;
            try
            {
                return Math.Clamp(_cpuCounter.NextValue(), 0f, 100f);
            }
            catch
            {
                return 0f;
            }
        }

        private static void SampleMemory(SystemStatusSnapshot snapshot)
        {
            try
            {
                var info = new ComputerInfo();
                ulong total = info.TotalPhysicalMemory;
                ulong available = info.AvailablePhysicalMemory;
                snapshot.MemoryTotalBytes = total;
                snapshot.MemoryUsedBytes = total > available ? total - available : 0;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[系统状态] 内存采样失败: {ex.Message}");
            }
        }

        #region GPU

        private void SampleGpu(SystemStatusSnapshot snapshot)
        {
            if (!_gpuCategoryChecked)
            {
                _gpuCategoryChecked = true;
                try
                {
                    _gpuCategoryExists = PerformanceCounterCategory.Exists("GPU Engine");
                }
                catch
                {
                    _gpuCategoryExists = false;
                }
            }

            if (!_gpuCategoryExists)
            {
                snapshot.GpuUsagePercent = null;
                return;
            }

            try
            {
                if ((DateTime.UtcNow - _lastGpuRefresh).TotalSeconds >= 5)
                {
                    RefreshGpuEngineCounters();
                    _lastGpuRefresh = DateTime.UtcNow;
                }

                if (_gpuEngineCounters.Count == 0)
                {
                    snapshot.GpuUsagePercent = 0f;
                }
                else
                {
                    // 按「显卡 + 引擎类型」把各进程占用加起来，再取最忙的引擎作为整体使用率
                    var sums = new Dictionary<string, double>();
                    var dead = new List<string>();
                    foreach (var pair in _gpuEngineCounters)
                    {
                        try
                        {
                            float value = pair.Value.NextValue();
                            if (value <= 0) continue;
                            string group = GetGpuEngineGroup(pair.Key);
                            sums[group] = sums.TryGetValue(group, out double cur) ? cur + value : value;
                        }
                        catch
                        {
                            dead.Add(pair.Key);
                        }
                    }

                    foreach (string key in dead)
                    {
                        RemoveCounter(_gpuEngineCounters, key);
                    }

                    double max = 0;
                    foreach (double v in sums.Values)
                    {
                        if (v > max) max = v;
                    }
                    snapshot.GpuUsagePercent = (float)Math.Clamp(max, 0, 100);
                }

                snapshot.GpuMemoryUsedBytes = SampleGpuMemory();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[系统状态] GPU 采样失败: {ex.Message}");
                snapshot.GpuUsagePercent = null;
            }
        }

        private void RefreshGpuEngineCounters()
        {
            var category = new PerformanceCounterCategory("GPU Engine");
            string[] names = category.GetInstanceNames();
            var current = new HashSet<string>(names);

            var removed = new List<string>();
            foreach (string key in _gpuEngineCounters.Keys)
            {
                if (!current.Contains(key)) removed.Add(key);
            }
            foreach (string key in removed)
            {
                RemoveCounter(_gpuEngineCounters, key);
            }

            foreach (string name in names)
            {
                if (_gpuEngineCounters.ContainsKey(name)) continue;
                try
                {
                    _gpuEngineCounters[name] = new PerformanceCounter("GPU Engine", "Utilization Percentage", name, true);
                }
                catch
                {
                }
            }
        }

        /// <summary>
        /// 实例名示例：pid_1234_luid_0x00000000_0x0000C5A1_phys_0_eng_0_engtype_3D
        /// </summary>
        private static string GetGpuEngineGroup(string instanceName)
        {
            string engineType = "unknown";
            int typeIdx = instanceName.IndexOf("_engtype_", StringComparison.OrdinalIgnoreCase);
            if (typeIdx >= 0)
            {
                engineType = instanceName.Substring(typeIdx + "_engtype_".Length);
                int hashIdx = engineType.IndexOf('#');
                if (hashIdx >= 0) engineType = engineType.Substring(0, hashIdx);
            }

            string luid = "";
            int luidIdx = instanceName.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
            if (luidIdx >= 0)
            {
                int end = instanceName.IndexOf("_phys_", luidIdx, StringComparison.OrdinalIgnoreCase);
                luid = end > luidIdx ? instanceName.Substring(luidIdx, end - luidIdx) : "";
            }

            return luid + "|" + engineType;
        }

        private ulong? SampleGpuMemory()
        {
            try
            {
                if ((DateTime.UtcNow - _lastGpuMemoryRefresh).TotalSeconds >= 5)
                {
                    RefreshGpuMemoryCounters();
                    _lastGpuMemoryRefresh = DateTime.UtcNow;
                }

                if (_gpuMemoryCounters.Count == 0) return null;

                double total = 0;
                var dead = new List<string>();
                foreach (var pair in _gpuMemoryCounters)
                {
                    try
                    {
                        total += pair.Value.NextValue();
                    }
                    catch
                    {
                        dead.Add(pair.Key);
                    }
                }
                foreach (string key in dead)
                {
                    RemoveCounter(_gpuMemoryCounters, key);
                }

                return total > 0 ? (ulong)total : 0;
            }
            catch
            {
                return null;
            }
        }

        private void RefreshGpuMemoryCounters()
        {
            var category = new PerformanceCounterCategory("GPU Adapter Memory");
            string[] names = category.GetInstanceNames();
            var current = new HashSet<string>(names);

            var removed = new List<string>();
            foreach (string key in _gpuMemoryCounters.Keys)
            {
                if (!current.Contains(key)) removed.Add(key);
            }
            foreach (string key in removed)
            {
                RemoveCounter(_gpuMemoryCounters, key);
            }

            foreach (string name in names)
            {
                if (!name.StartsWith("luid_", StringComparison.OrdinalIgnoreCase)) continue;
                if (_gpuMemoryCounters.ContainsKey(name)) continue;
                try
                {
                    _gpuMemoryCounters[name] = new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", name, true);
                }
                catch
                {
                }
            }
        }

        private static void RemoveCounter(Dictionary<string, PerformanceCounter> counters, string key)
        {
            if (counters.TryGetValue(key, out var counter))
            {
                counters.Remove(key);
                try { counter.Dispose(); } catch { }
            }
        }

        #endregion

        #region 网络

        private void SampleNetwork(SystemStatusSnapshot snapshot)
        {
            try
            {
                DateTime now = DateTime.UtcNow;
                var current = new Dictionary<string, (long Received, long Sent)>();

                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    try
                    {
                        var stats = nic.GetIPStatistics();
                        current[nic.Id] = (stats.BytesReceived, stats.BytesSent);
                    }
                    catch
                    {
                    }
                }

                if (_netPrevTime != DateTime.MinValue)
                {
                    double seconds = (now - _netPrevTime).TotalSeconds;
                    if (seconds > 0.05)
                    {
                        double rx = 0, tx = 0;
                        foreach (var pair in current)
                        {
                            if (!_netPrev.TryGetValue(pair.Key, out var prev)) continue;
                            long dRx = pair.Value.Received - prev.Received;
                            long dTx = pair.Value.Sent - prev.Sent;
                            if (dRx > 0) rx += dRx;
                            if (dTx > 0) tx += dTx;
                        }
                        snapshot.NetworkDownBytesPerSec = rx / seconds;
                        snapshot.NetworkUpBytesPerSec = tx / seconds;
                    }
                }

                _netPrev.Clear();
                foreach (var pair in current) _netPrev[pair.Key] = pair.Value;
                _netPrevTime = now;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[系统状态] 网络采样失败: {ex.Message}");
            }
        }

        #endregion

        #region 磁盘

        private static void SampleDrives(SystemStatusSnapshot snapshot)
        {
            var drives = new List<DriveStatus>();
            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (!drive.IsReady || drive.DriveType != DriveType.Fixed) continue;

                        ulong total = (ulong)drive.TotalSize;
                        if (total == 0) continue;

                        ulong free = (ulong)drive.AvailableFreeSpace;
                        ulong used = total > free ? total - free : 0;

                        string label = "";
                        try { label = drive.VolumeLabel ?? ""; } catch { }

                        drives.Add(new DriveStatus
                        {
                            Name = drive.Name.TrimEnd('\\'),
                            Label = label,
                            TotalBytes = total,
                            UsedBytes = used,
                            UsagePercent = Math.Clamp((double)used / total * 100.0, 0, 100)
                        });
                    }
                    catch
                    {
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[系统状态] 磁盘采样失败: {ex.Message}");
            }

            drives.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            snapshot.Drives = drives;
        }

        #endregion

        #region 格式化

        public static string FormatBytes(ulong bytes)
        {
            double gb = bytes / 1024.0 / 1024.0 / 1024.0;
            if (gb >= 1.0) return gb.ToString("0.0", CultureInfo.InvariantCulture) + " GB";

            double mb = bytes / 1024.0 / 1024.0;
            if (mb >= 1.0) return mb.ToString("0", CultureInfo.InvariantCulture) + " MB";

            double kb = bytes / 1024.0;
            return kb.ToString("0", CultureInfo.InvariantCulture) + " KB";
        }

        public static string FormatSpeed(double bytesPerSec)
        {
            if (bytesPerSec < 0) bytesPerSec = 0;
            if (bytesPerSec < 1024.0) return bytesPerSec.ToString("0", CultureInfo.InvariantCulture) + " B/s";
            if (bytesPerSec < 1024.0 * 1024.0) return (bytesPerSec / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB/s";
            if (bytesPerSec < 1024.0 * 1024.0 * 1024.0) return (bytesPerSec / 1024.0 / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB/s";
            return (bytesPerSec / 1024.0 / 1024.0 / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB/s";
        }

        #endregion

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            lock (_lock)
            {
                try { _cpuCounter?.Dispose(); } catch { }
                _cpuCounter = null;

                foreach (var counter in _gpuEngineCounters.Values)
                {
                    try { counter.Dispose(); } catch { }
                }
                _gpuEngineCounters.Clear();

                foreach (var counter in _gpuMemoryCounters.Values)
                {
                    try { counter.Dispose(); } catch { }
                }
                _gpuMemoryCounters.Clear();
            }
        }
    }
}
