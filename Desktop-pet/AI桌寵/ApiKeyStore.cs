using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SmartDesktopPet
{
    /// <summary>
    /// 用 Windows DPAPI（当前用户作用域）加密保存 API Key。
    /// 密文只能由同一台电脑上的同一个 Windows 用户解开，文件被拷走也无法还原。
    /// </summary>
    public static class ApiKeyStore
    {
        private static readonly string StoreDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CongYuPet");

        private static readonly string StorePath = Path.Combine(StoreDir, "apikey.dat");

        public static string? Load()
        {
            try
            {
                if (!File.Exists(StorePath)) return null;

                byte[] encrypted = File.ReadAllBytes(StorePath);
                byte[] plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                string key = Encoding.UTF8.GetString(plain).Trim();
                return string.IsNullOrEmpty(key) ? null : key;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ApiKeyStore] 读取失败: {ex.Message}");
                return null;
            }
        }

        public static bool Save(string apiKey)
        {
            try
            {
                Directory.CreateDirectory(StoreDir);
                byte[] plain = Encoding.UTF8.GetBytes(apiKey.Trim());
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

        public static void Clear()
        {
            try
            {
                if (File.Exists(StorePath)) File.Delete(StorePath);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ApiKeyStore] 清除失败: {ex.Message}");
            }
        }
    }
}
