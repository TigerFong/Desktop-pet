using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SmartDesktopPet
{
    /// <summary>
    /// 用 Windows DPAPI（当前用户作用域）加密保存 API Key。
    /// 按接口地址的 host 分别保存，切换服务商时不会互相覆盖。
    /// 密文只能由同一台电脑上的同一个 Windows 用户解开，文件被拷走也无法还原。
    /// </summary>
    public static class ApiKeyStore
    {
        private const string DefaultScope = "open.bigmodel.cn";

        private static readonly string StoreDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CongYuPet");

        private static readonly string StorePath = Path.Combine(StoreDir, "apikeys.dat");
        private static readonly string LegacyStorePath = Path.Combine(StoreDir, "apikey.dat");

        /// <summary>
        /// 按作用域读取 API Key。scope 传 API 地址的 host（例如 open.bigmodel.cn）。
        /// </summary>
        public static string? Load(string scope)
        {
            string normalized = NormalizeScope(scope);
            var all = LoadAll();
            return all.TryGetValue(normalized, out var key) && !string.IsNullOrEmpty(key) ? key : null;
        }

        public static bool Save(string scope, string apiKey)
        {
            try
            {
                string normalized = NormalizeScope(scope);
                string trimmed = apiKey?.Trim() ?? "";
                if (string.IsNullOrEmpty(trimmed)) return false;

                var all = LoadAll();
                all[normalized] = trimmed;
                return SaveAll(all);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ApiKeyStore] 保存失败: {ex.Message}");
                return false;
            }
        }

        public static void Clear(string scope)
        {
            try
            {
                string normalized = NormalizeScope(scope);
                var all = LoadAll();
                if (!all.Remove(normalized)) return;

                if (all.Count == 0)
                {
                    if (File.Exists(StorePath)) File.Delete(StorePath);
                }
                else
                {
                    SaveAll(all);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ApiKeyStore] 清除失败: {ex.Message}");
            }
        }

        // ---- 兼容旧接口：默认作用域为智谱 ----
        public static string? Load() => Load(DefaultScope);
        public static bool Save(string apiKey) => Save(DefaultScope, apiKey);
        public static void Clear() => Clear(DefaultScope);

        private static string NormalizeScope(string scope)
        {
            return string.IsNullOrWhiteSpace(scope) ? DefaultScope : scope.Trim().ToLowerInvariant();
        }

        private static Dictionary<string, string> LoadAll()
        {
            try
            {
                if (File.Exists(StorePath))
                {
                    byte[] encrypted = File.ReadAllBytes(StorePath);
                    byte[] plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                    string json = Encoding.UTF8.GetString(plain);
                    var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                    if (dict != null)
                    {
                        return new Dictionary<string, string>(dict, StringComparer.OrdinalIgnoreCase);
                    }
                }

                // 旧版单 Key 文件（%APPDATA%\CongYuPet\apikey.dat）迁移到按作用域存储
                if (File.Exists(LegacyStorePath))
                {
                    byte[] encrypted = File.ReadAllBytes(LegacyStorePath);
                    byte[] plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                    string legacyKey = Encoding.UTF8.GetString(plain).Trim();
                    if (!string.IsNullOrEmpty(legacyKey))
                    {
                        var migrated = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        {
                            [DefaultScope] = legacyKey
                        };
                        if (SaveAll(migrated))
                        {
                            try { File.Delete(LegacyStorePath); } catch { }
                        }
                        return migrated;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ApiKeyStore] 读取失败: {ex.Message}");
            }

            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private static bool SaveAll(Dictionary<string, string> all)
        {
            try
            {
                Directory.CreateDirectory(StoreDir);
                string json = JsonSerializer.Serialize(all);
                byte[] plain = Encoding.UTF8.GetBytes(json);
                byte[] encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
                File.WriteAllBytes(StorePath, encrypted);
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ApiKeyStore] 保存失败: {ex.Message}");
                return false;
            }
        }
    }
}
