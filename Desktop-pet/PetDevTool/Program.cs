using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace PetDevTool
{
    internal sealed class DevFavorSaveData
    {
        public int Version { get; set; } = 2;
        public int Score { get; set; } = 0;
        public System.Collections.Generic.HashSet<string> UnlockedEvents { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public int StreakDays { get; set; } = 0;
        public string LastCheckInDate { get; set; } = "";
        public string DailyChatDate { get; set; } = "";
        public int DailyChatGain { get; set; } = 0;
        public int AngerLevel { get; set; } = 0;
        public string LastGreetingPeriod { get; set; } = "";
    }

    static class Program
    {
        // ⚠️ 這串密鑰必須跟 MainWindow.xaml.cs 的 FavorabilitySecret 完全一樣
        private const string FavorabilitySecret = "C0ngYu_2024_S3cr3t_K3y_!@#$%^&*";

        // ⚠️ 這個路徑必須跟 MainWindow.xaml.cs 的 _favorabilityFilePath 完全一樣
        private static readonly string FavorabilityFilePath = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory,
            "favorability.dat");

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var data = ReadData();
            string currentStr = data.Score.ToString();

            string input = Microsoft.VisualBasic.Interaction.InputBox(
                $"目前好感度：{currentStr}\n已解鎖事件數：{data.UnlockedEvents.Count}\n\n請輸入新的好感度（0 ~ 999）：",
                "叢雨開發者工具",
                currentStr);

            if (string.IsNullOrWhiteSpace(input)) return;

            if (!int.TryParse(input, out int newValue))
            {
                MessageBox.Show("請輸入有效的數字！", "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            data.Score = Math.Max(0, Math.Min(999, newValue));
            WriteData(data);

            MessageBox.Show($"✅ 好感度已成功設定為 {data.Score}（v2 簽章格式）！\n\n請重新啟動桌寵程式。",
                "成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        static DevFavorSaveData ReadData()
        {
            try
            {
                if (!File.Exists(FavorabilityFilePath)) return new DevFavorSaveData();
                string content = File.ReadAllText(FavorabilityFilePath, Encoding.UTF8).Trim();
                var parts = content.Split('|');

                if (parts.Length == 3 && parts[0] == "v2")
                {
                    if (parts[2] != ComputeHmac($"v2|{parts[1]}")) return new DevFavorSaveData();
                    string json = Encoding.UTF8.GetString(Convert.FromBase64String(parts[1]));
                    return JsonSerializer.Deserialize<DevFavorSaveData>(json) ?? new DevFavorSaveData();
                }

                if (parts.Length == 2 && parts[1] == ComputeHmac(parts[0]))
                {
                    return new DevFavorSaveData { Score = int.TryParse(parts[0], out int v) ? v : 0 };
                }

                return new DevFavorSaveData();
            }
            catch { return new DevFavorSaveData(); }
        }

        static void WriteData(DevFavorSaveData data)
        {
            try
            {
                string? dir = Path.GetDirectoryName(FavorabilityFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                data.Version = 2;
                string json = JsonSerializer.Serialize(data);
                string base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
                string sign = ComputeHmac($"v2|{base64}");
                File.WriteAllText(FavorabilityFilePath, $"v2|{base64}|{sign}", Encoding.UTF8);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"寫入失敗：{ex.Message}", "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        static string ComputeHmac(string value)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(FavorabilitySecret));
            return Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(value)));
        }
    }
}
