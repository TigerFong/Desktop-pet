using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;

namespace SmartDesktopPet
{
    public partial class FavorabilityCardWindow : Window
    {
        private readonly Action<string> _onReplayEvent;

        private sealed class CostumeBadgeVm
        {
            public string Name { get; init; } = "";
            public string StatusText { get; init; } = "";
            public MediaBrush CardBg { get; init; } = System.Windows.Media.Brushes.Transparent;
            public MediaBrush BorderBg { get; init; } = System.Windows.Media.Brushes.Gray;
            public MediaBrush TextFg { get; init; } = System.Windows.Media.Brushes.Black;
            public MediaBrush SubFg { get; init; } = System.Windows.Media.Brushes.Gray;
        }

        private sealed class MemoryItemVm
        {
            public string EventId { get; init; } = "";
            public string DisplayTitle { get; init; } = "";
            public string SubText { get; init; } = "";
            public MediaBrush TitleBrush { get; init; } = System.Windows.Media.Brushes.Black;
            public Visibility ReplayVisibility { get; init; } = Visibility.Collapsed;
        }

        public FavorabilityCardWindow(FavorSaveData data, Action<string> onReplayEvent)
        {
            InitializeComponent();
            _onReplayEvent = onReplayEvent;
            Refresh(data);
        }

        public void Refresh(FavorSaveData data)
        {
            var stage = FavorabilitySystem.GetStage(data.Score);
            var progress = FavorabilitySystem.GetProgressToNextStage(data.Score);

            StageBadgeText.Text = stage.Title;
            ScoreText.Text = $"{data.Score} / {FavorabilitySystem.MaxScore}";
            StageDescText.Text = stage.Description;

            // Update progress bar width after layout (and immediately using card inner width estimate)
            double barTotalWidth = 310.0;
            ProgressFill.Width = Math.Max(data.Score > 0 ? 8 : 0, barTotalWidth * (progress.Percent / 100.0));
            ProgressHintText.Text = progress.IsMax
                ? "已達最高羈絆 ★"
                : stage.Stage == FavorStage.TrueLove
                    ? $"距離極限滿分還需 {progress.Target - progress.Current} 點"
                    : $"距離下一階段（{progress.Target} 點）還需 {progress.Target - progress.Current} 點";

            StreakText.Text = $"{Math.Max(0, data.StreakDays)} 天";

            string today = DateTime.Now.ToString("yyyy-MM-dd");
            int todayGain = data.DailyChatDate == today ? data.DailyChatGain : 0;
            DailyGainText.Text = $"{todayGain} / {FavorabilitySystem.DailyChatGainCap}";

            if (data.AngerLevel >= FavorabilitySystem.AngerThreshold)
            {
                MoodText.Text = "鬧彆扭";
                MoodText.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xB9, 0x1C, 0x1C));
                AngerBanner.Visibility = Visibility.Visible;
            }
            else if (data.AngerLevel >= 1)
            {
                MoodText.Text = "小賭氣";
                MoodText.Foreground = new SolidColorBrush(MediaColor.FromRgb(0xD9, 0x77, 0x06));
                AngerBanner.Visibility = Visibility.Collapsed;
            }
            else
            {
                MoodText.Text = data.Score >= 150 ? "甜蜜" : data.Score >= 30 ? "愉悅" : "平穩";
                MoodText.SetResourceReference(TextBlock.ForegroundProperty, "BubbleInkBrush");
                AngerBanner.Visibility = Visibility.Collapsed;
            }

            // Costume unlock badges
            var accentBrush = (MediaBrush)TryFindResource("BubbleAccentBrush") ?? System.Windows.Media.Brushes.MediumPurple;
            var inkBrush = (MediaBrush)TryFindResource("BubbleInkBrush") ?? System.Windows.Media.Brushes.Black;
            var hintBrush = (MediaBrush)TryFindResource("BubbleHintBrush") ?? System.Windows.Media.Brushes.Gray;
            var micBg = (MediaBrush)TryFindResource("MicIdleBrush") ?? System.Windows.Media.Brushes.White;
            var borderBrush = (MediaBrush)TryFindResource("BubbleBorderBrush") ?? System.Windows.Media.Brushes.LightGray;

            var costumes = new[] { "Shendao", "Uniform", "Casual", "Yukata" };
            var costumeVms = new List<CostumeBadgeVm>();
            foreach (var key in costumes)
            {
                bool unlocked = FavorabilitySystem.IsCostumeUnlocked(key, data.Score);
                int req = FavorabilitySystem.GetCostumeRequiredScore(key);
                costumeVms.Add(new CostumeBadgeVm
                {
                    Name = FavorabilitySystem.GetCostumeDisplayName(key),
                    StatusText = unlocked ? "已解鎖" : $"需 {req} 點",
                    CardBg = unlocked ? micBg : new SolidColorBrush(MediaColor.FromArgb(0x18, 0x00, 0x00, 0x00)),
                    BorderBg = unlocked ? accentBrush : borderBrush,
                    TextFg = unlocked ? inkBrush : hintBrush,
                    SubFg = unlocked ? accentBrush : hintBrush
                });
            }
            CostumeItems.ItemsSource = costumeVms;

            // Memories list
            int unlockedCount = 0;
            var memoryVms = new List<MemoryItemVm>();
            foreach (var ev in FavorabilitySystem.Milestones)
            {
                bool isUnlocked = data.UnlockedEvents.Contains(ev.Id) || data.Score >= ev.RequiredScore;
                if (isUnlocked) unlockedCount++;

                memoryVms.Add(new MemoryItemVm
                {
                    EventId = ev.Id,
                    DisplayTitle = isUnlocked ? $"♥ {ev.Title}" : $"🔒 {ev.RequiredScore} 點回憶",
                    SubText = isUnlocked ? $"解鎖門檻 {ev.RequiredScore} 點 · {ev.RewardTag}" : $"好感度達 {ev.RequiredScore} 點後解鎖",
                    TitleBrush = isUnlocked ? inkBrush : hintBrush,
                    ReplayVisibility = isUnlocked ? Visibility.Visible : Visibility.Collapsed
                });
            }
            MemoryCountText.Text = $"{unlockedCount} / {FavorabilitySystem.Milestones.Count}";
            MemoriesList.ItemsSource = memoryVms;
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void ReplayButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button btn && btn.Tag is string eventId)
            {
                _onReplayEvent?.Invoke(eventId);
                Close();
            }
        }
    }
}
