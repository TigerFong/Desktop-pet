using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmartDesktopPet
{
    /// <summary>
    /// 系统状态窗口：CPU、内存、GPU、网络速度与各固定磁盘占用，每秒刷新一次
    /// </summary>
    public partial class SystemStatusWindow : Window
    {
        public sealed class DiskDisplayItem : INotifyPropertyChanged
        {
            private double _usagePercent;
            private string _labelText = "";
            private string _detailText = "";

            public string Name { get; }

            public string LabelText
            {
                get => _labelText;
                set
                {
                    if (_labelText == value) return;
                    _labelText = value;
                    OnPropertyChanged(nameof(LabelText));
                }
            }

            public string DetailText
            {
                get => _detailText;
                set
                {
                    if (_detailText == value) return;
                    _detailText = value;
                    OnPropertyChanged(nameof(DetailText));
                }
            }

            public double UsagePercent
            {
                get => _usagePercent;
                set
                {
                    if (Math.Abs(_usagePercent - value) < 0.001) return;
                    _usagePercent = value;
                    OnPropertyChanged(nameof(UsagePercent));
                    OnPropertyChanged(nameof(IsHigh));
                }
            }

            public bool IsHigh => _usagePercent >= 90;

            public DiskDisplayItem(string name)
            {
                Name = name;
            }

            public event PropertyChangedEventHandler? PropertyChanged;

            private void OnPropertyChanged(string propertyName)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }
        }

        private readonly SystemStatusService _service;
        private readonly ObservableCollection<DiskDisplayItem> _disks = new();
        private readonly DispatcherTimer _timer;
        private static readonly SolidColorBrush WarnBrush = CreateFrozenBrush(0xE0, 0x5A, 0x6B);

        public SystemStatusWindow(SystemStatusService service)
        {
            InitializeComponent();
            _service = service;
            DiskList.ItemsSource = _disks;

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (_, _) => Refresh();
            Loaded += (_, _) =>
            {
                Refresh();
                _timer.Start();
            };
            Closed += (_, _) => _timer.Stop();
        }

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private void Refresh()
        {
            try
            {
                UpdateUi(_service.Sample());
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[系统状态] 刷新失败: {ex.Message}");
            }
        }

        private void UpdateUi(SystemStatusSnapshot s)
        {
            CpuValueText.Text = $"{s.CpuUsagePercent:0}%";
            CpuBar.Value = Math.Clamp(s.CpuUsagePercent, 0, 100);
            ApplyBarWarn(CpuBar, s.CpuUsagePercent, 85);

            MemoryValueText.Text = $"{s.MemoryUsagePercent:0}%";
            MemoryBar.Value = Math.Clamp(s.MemoryUsagePercent, 0, 100);
            ApplyBarWarn(MemoryBar, s.MemoryUsagePercent, 85);
            MemorySubText.Text = $"已用 {SystemStatusService.FormatBytes(s.MemoryUsedBytes)} / {SystemStatusService.FormatBytes(s.MemoryTotalBytes)}";

            if (s.GpuUsagePercent.HasValue)
            {
                double gpu = s.GpuUsagePercent.Value;
                GpuValueText.Text = $"{gpu:0}%";
                GpuBar.Value = Math.Clamp(gpu, 0, 100);
                ApplyBarWarn(GpuBar, gpu, 85);
                GpuSubText.Text = s.GpuMemoryUsedBytes.HasValue
                    ? $"显存已用 {SystemStatusService.FormatBytes(s.GpuMemoryUsedBytes.Value)}"
                    : "实时使用率";
            }
            else
            {
                GpuValueText.Text = "--";
                GpuBar.Value = 0;
                ApplyBarWarn(GpuBar, 0, 85);
                GpuSubText.Text = "此系统无法读取 GPU 使用率";
            }

            NetDownText.Text = "↓ " + SystemStatusService.FormatSpeed(s.NetworkDownBytesPerSec);
            NetUpText.Text = "↑ " + SystemStatusService.FormatSpeed(s.NetworkUpBytesPerSec);

            SyncDisks(s.Drives);

            UpdatedText.Text = $"每秒自动更新 · 更新于 {s.SampledAt:HH:mm:ss}";
        }

        private void SyncDisks(List<DriveStatus> drives)
        {
            bool rebuild = _disks.Count != drives.Count;
            if (!rebuild)
            {
                for (int i = 0; i < drives.Count; i++)
                {
                    if (_disks[i].Name != drives[i].Name)
                    {
                        rebuild = true;
                        break;
                    }
                }
            }

            if (rebuild)
            {
                _disks.Clear();
                foreach (var drive in drives)
                {
                    _disks.Add(new DiskDisplayItem(drive.Name));
                }
            }

            for (int i = 0; i < drives.Count; i++)
            {
                var drive = drives[i];
                _disks[i].LabelText = drive.Label;
                _disks[i].DetailText = $"已用 {SystemStatusService.FormatBytes(drive.UsedBytes)} / {SystemStatusService.FormatBytes(drive.TotalBytes)}（{drive.UsagePercent:0}%）";
                _disks[i].UsagePercent = drive.UsagePercent;
            }

            DiskEmptyHint.Visibility = drives.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            DiskList.Visibility = drives.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            DiskSummaryText.Text = drives.Count > 0 ? $"{drives.Count} 个磁盘" : "";
        }

        private static void ApplyBarWarn(System.Windows.Controls.ProgressBar bar, double value, double threshold)
        {
            if (value >= threshold)
            {
                bar.Foreground = WarnBrush;
            }
            else
            {
                bar.ClearValue(System.Windows.Controls.Control.ForegroundProperty);
            }
        }

        private void Header_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
                DragMove();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
