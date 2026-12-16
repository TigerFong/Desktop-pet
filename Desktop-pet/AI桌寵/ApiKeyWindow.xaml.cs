using System.Windows;

namespace SmartDesktopPet
{
    public partial class ApiKeyWindow : Window
    {
        public string ApiKey { get; private set; } = "";

        public ApiKeyWindow(string? currentKey = null)
        {
            InitializeComponent();
            if (!string.IsNullOrEmpty(currentKey))
            {
                KeyBox.Password = currentKey;
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            string key = KeyBox.Password.Trim();
            if (string.IsNullOrEmpty(key))
            {
                System.Windows.MessageBox.Show(this, "API Key 不能为空。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ApiKey = key;
            DialogResult = true;
        }
    }
}
