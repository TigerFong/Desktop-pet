using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace SmartDesktopPet
{
    /// <summary>
    /// 待辦事項清單視窗：只負責查看與刪除，新增提醒改在對話框裡直接跟叢雨說
    /// </summary>
    public partial class TodoWindow : Window
    {
        public class TodoDisplayItem
        {
            public MainWindow.TodoItem Source { get; }
            public string Task => Source.Task;
            public string TimeText { get; }

            public TodoDisplayItem(MainWindow.TodoItem source)
            {
                Source = source;
                if (DateTime.TryParseExact(source.ReminderTimeStr, "yyyy/MM/dd/HH/mm",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime target))
                {
                    string[] weekdays = { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };
                    TimeText = target.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "（" + weekdays[(int)target.DayOfWeek] + "）";
                }
                else
                {
                    TimeText = source.ReminderTimeStr;
                }
            }
        }

        private readonly ObservableCollection<TodoDisplayItem> _items = new ObservableCollection<TodoDisplayItem>();
        private readonly Action<MainWindow.TodoItem>? _onDelete;

        public TodoWindow(List<MainWindow.TodoItem> items, Action<MainWindow.TodoItem>? onDelete = null)
        {
            InitializeComponent();
            _onDelete = onDelete;

            foreach (var item in items)
            {
                _items.Add(new TodoDisplayItem(item));
            }

            TodoList.ItemsSource = _items;
            UpdateEmptyState();
        }

        private void UpdateEmptyState()
        {
            EmptyHint.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void DeleteItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button button && button.Tag is TodoDisplayItem item)
            {
                _items.Remove(item);
                _onDelete?.Invoke(item.Source);
                UpdateEmptyState();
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
