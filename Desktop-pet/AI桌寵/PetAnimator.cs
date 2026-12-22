using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Image = System.Windows.Controls.Image;
using Panel = System.Windows.Controls.Panel;

namespace SmartDesktopPet
{
    /// <summary>
    /// 逐帧动画播放器（演出逻辑参考 Downloads/live2d_4_6_6_studio.html）。
    /// 帧素材来自 Desktop-pet/&lt;服装文件夹&gt;/（神刀服 / 學生制服 / 常服 / 浴衣），
    /// 由 csproj 在构建时复制到输出目录 Frames/&lt;Outfit&gt;/。
    ///
    /// 帧约定：
    ///   normal / happy / angry / shy / surprise / dislike —— 表情帧（持续状态）
    ///   expr_blink_closed —— 闭眼叠加帧（仅眼睛不同，叠在 normal 帧上做零闪烁眨眼）
    ///   overlay_&lt;情绪&gt; —— 纯脸部叠加层，给动作帧（中性表情）套上当前情绪
    ///   pose_wave_1 / pose_wave_2 / pose_cheer / pose_think / pose_greet / pose_hips / pose_heart —— 动作帧
    ///
    /// 何时用什么（MainWindow 的调用约定）：
    ///   启动 / 打招呼   → PlayGreeting(delay)：延迟片刻后双帧挥手（wave，pose_wave_1 ↔ pose_wave_2 每 280ms 切换）
    ///   换装完成        → PlayGreet(delay)：淡入新衣服后优雅问好（pose_greet + 鞠躬位移）
    ///   单击角色        → OnPetClicked()：普通状态随机轻互动（不乱冒生气青筋）；情绪状态在冷却外重演对应动作
    ///   AI 思考中       → SetThinking(true)：延迟 0.45s 后再托腮思考（pose_think +「?」循环），避免秒回时画面抽搐
    ///   情绪变化        → SetExpression(expr, true)：
    ///                       happy    → 欢呼 pose_cheer + overlay_happy（蹦跳 + 星星）
    ///                       angry    → 叉腰 pose_hips  + overlay_angry（甩头 + 青筋）
    ///                       shy      → 比心 pose_heart + overlay_shy  （摇晃 + 爱心）
    ///                       surprise → surprise 帧（跳起 +「!」+ 放射线）
    ///                       dislike  → dislike 帧（下沉 + 汗线）
    ///   待机空闲        → 每 28~50 秒偶尔托腮 / 叉腰 / 轻挥（纯姿势不带怒气青筋或疑问特效）；平静时零闪烁眨眼 + 轻微呼吸
    ///   拖拽            → 身体顺着惯性倾斜，松手挤压回弹
    /// </summary>
    internal sealed class PetAnimator
    {
        // ---------------- 时间参数（秒）
        private const double FadeExpr = 0.14;    // 表情帧交叉淡入
        private const double FadeWave = 0.11;    // 挥手双帧切换
        private const double FadeOutfit = 0.16;  // 换装
        private const double DipDur = 0.24;      // 动作切入的「下蹲—弹起」过场
        private const double WaveToggle = 0.28;  // 挥手双帧间隔
        private const double LandDur = 0.45;     // 拖拽落地挤压回弹
        private const double ThinkDelay = 0.45;  // AI 思考延迟进入托腮，避免秒回抽搐
        private const double ExprCooldown = 3.0; // 同情绪连续触发防抖（秒）
        private const double IdleMinFirst = 18.0;
        private const double IdleSpanFirst = 12.0;
        private const double IdleMin = 28.0;
        private const double IdleSpan = 22.0;
        private const double IdleAfterActionMin = 24.0;
        private const double IdleAfterActionSpan = 18.0;

        private sealed class Slot
        {
            public Grid Root = null!;
            public Image Frame = null!;
            public Image Overlay = null!;
        }

        private readonly Slot[] _slots = new Slot[2];
        private readonly MatrixTransform _rootXf;
        private readonly Image _blinkOverlay;
        private readonly PetFx _fx;
        private readonly Random _rng = new Random();
        private readonly Stopwatch _clock = new Stopwatch();

        // 帧缓存（LRU，控制解码后的位图内存）
        private readonly Dictionary<string, BitmapImage?> _cache = new();
        private readonly List<string> _lru = new();

        private string _outfit = "";
        private string _framesDir = "";
        private string _expr = "normal";
        private bool _thinking;

        // 当前动作：mode="" 表示仅显示表情帧
        private string _mode = "";
        private bool _modeIsAction;
        private double _modeStart, _modeDur;
        private string _actionOverlay = "";

        // 特效
        private string _fxTag = "";
        private double _fxStart;

        // 下蹲—弹起过场
        private bool _dipping;
        private double _dipStart;
        private bool _dipSwapped;
        private string _dipFrame = "", _dipOverlay = "";

        // 挥手双帧
        private int _waveFrame;
        private double _waveNextToggle;

        // 眨眼
        private double _nextBlinkAt = 2.6, _blinkStart;

        // 待机小动作与延迟触发
        private double _nextIdleAt = 20.0;
        private string _lastClickAction = "";
        private string _lastIdleAction = "";
        private double _thinkEnterAt = -1;
        private double _lastEmotionActionAt = -10;
        private string _lastEmotionActionExpr = "";
        private string _pendingMode = "";
        private double _pendingDur;
        private double _pendingAt = -1;
        private bool _pendingWithFx = true;

        // 拖拽
        private bool _dragging, _dragOnPet, _dragMoved;
        private double _dragDx, _dragAccum, _dragLean;
        private double _landStart = -10;

        // 交叉淡入淡出：_cur 槽完全显示 _curFrame/_curOverlay，_fadeSlot 槽淡入 _nextFrame/_nextOverlay
        private bool _fading;
        private int _cur, _fadeSlot;
        private double _fadeStart, _fadeDur;
        private string _curFrame = "", _curOverlay = "", _nextFrame = "", _nextOverlay = "";

        private double _lastTick;

        public PetAnimator(MatrixTransform rootXf,
                           Grid slotA, Image frameA, Image overlayA,
                           Grid slotB, Image frameB, Image overlayB,
                           Image blinkOverlay, Canvas fxCanvas)
        {
            _rootXf = rootXf;
            _slots[0] = new Slot { Root = slotA, Frame = frameA, Overlay = overlayA };
            _slots[1] = new Slot { Root = slotB, Frame = frameB, Overlay = overlayB };
            _blinkOverlay = blinkOverlay;
            _fx = new PetFx(fxCanvas);
            _clock.Start();
        }

        private double Now => _clock.Elapsed.TotalSeconds;

        // ---------------------------------------------------------------- 资源加载
        public void Load(string costume, string expr)
        {
            double now = Now;
            _outfit = costume;
            _framesDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Frames", costume);
            _cache.Clear();
            _lru.Clear();

            _expr = expr;
            _thinking = false;
            _mode = ""; _modeIsAction = false; _modeDur = 0; _actionOverlay = "";
            _fxTag = ""; _fx.Clear();
            _dipping = false; _fading = false;
            _curFrame = ""; _curOverlay = "";
            _slots[0].Root.Opacity = 0;
            _slots[1].Root.Opacity = 0;
            _cur = 0;

            _blinkOverlay.Source = LoadFrame("expr_blink_closed");
            _blinkOverlay.Opacity = 0;
            _blinkStart = 0;
            _nextBlinkAt = now + 2.6;
            _nextIdleAt = now + IdleMinFirst + _rng.NextDouble() * IdleSpanFirst;
            _thinkEnterAt = -1;
            _pendingAt = -1;
            _pendingMode = "";
            _lastEmotionActionAt = -10;
            _lastEmotionActionExpr = "";
            _lastTick = now;
            _dragLean = 0; _dragDx = 0; _dragging = false; _landStart = -10;

            Show(expr, "", 0, now);
        }

        /// <summary>换装：保留当前画面（动作/表情）作为底，淡入新服装的同一帧。</summary>
        public void SwitchCostume(string costume)
        {
            if (costume == _outfit) return;
            double now = Now;
            string frame = _fading ? _nextFrame : _curFrame;
            string overlay = _fading ? _nextOverlay : _curOverlay;
            if (_fading) CompleteFade();

            _outfit = costume;
            _framesDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Frames", costume);
            _cache.Clear();
            _lru.Clear();
            _blinkOverlay.Source = LoadFrame("expr_blink_closed");

            _curFrame = ""; _curOverlay = "";   // 迫使 Show 重新淡入新服装的同一帧（旧画面留在底层槽）
            Show(frame, overlay, FadeOutfit, now);
        }

        private BitmapImage? LoadFrame(string name)
        {
            string key = _outfit + "/" + name;
            if (_cache.TryGetValue(key, out var cached))
            {
                _lru.Remove(key);
                _lru.Add(key);
                return cached;
            }
            string path = Path.Combine(_framesDir, name + ".png");
            BitmapImage? img = null;
            if (File.Exists(path))
            {
                try
                {
                    img = new BitmapImage();
                    img.BeginInit();
                    img.UriSource = new Uri(path, UriKind.Absolute);
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.EndInit();
                    img.Freeze();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[逐帧動畫] 載入失敗 {path}: {ex.Message}");
                    img = null;
                }
            }
            else
            {
                Debug.WriteLine($"[逐帧動畫] 缺少帧文件: {path}");
            }
            _cache[key] = img;
            _lru.Add(key);
            TrimCache();
            return img;
        }

        private void TrimCache()
        {
            const int cap = 8;
            if (_cache.Count <= cap) return;
            string pinA = _outfit + "/" + _curFrame;
            string pinB = _outfit + "/" + _nextFrame;
            string pinBlink = _outfit + "/expr_blink_closed";
            for (int i = 0; i < _lru.Count && _cache.Count > cap;)
            {
                string k = _lru[i];
                if (k == pinA || k == pinB || k == pinBlink) { i++; continue; }
                _cache.Remove(k);
                _lru.RemoveAt(i);
            }
        }

        // ---------------------------------------------------------------- 画面槽 / 交叉淡入淡出
        private void SetSlot(Slot s, string frame, string overlay)
        {
            s.Frame.Source = LoadFrame(frame);
            if (overlay.Length > 0)
            {
                var bmp = LoadFrame(overlay);
                s.Overlay.Source = bmp;
                s.Overlay.Visibility = bmp != null ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                s.Overlay.Source = null;
                s.Overlay.Visibility = Visibility.Collapsed;
            }
        }

        private void Show(string frame, string overlay, double fade, double now)
        {
            if (!_fading && frame == _curFrame && overlay == _curOverlay) return;
            if (_fading) CompleteFade();
            if (frame == _curFrame && overlay == _curOverlay) return;

            int inc = 1 - _cur;
            SetSlot(_slots[inc], frame, overlay);
            _slots[inc].Root.Opacity = fade <= 0 ? 1.0 : 0.0;
            Panel.SetZIndex(_slots[inc].Root, 1);
            Panel.SetZIndex(_slots[_cur].Root, 0);
            _nextFrame = frame;
            _nextOverlay = overlay;
            if (fade <= 0)
            {
                FinishShow(inc);
                return;
            }
            _fading = true;
            _fadeSlot = inc;
            _fadeStart = now;
            _fadeDur = fade;
        }

        private void CompleteFade()
        {
            if (!_fading) return;
            _slots[_fadeSlot].Root.Opacity = 1.0;
            FinishShow(_fadeSlot);
        }

        private void FinishShow(int slot)
        {
            _slots[1 - slot].Root.Opacity = 0.0;
            _cur = slot;
            _curFrame = _nextFrame;
            _curOverlay = _nextOverlay;
            _fading = false;
        }

        // ---------------------------------------------------------------- 对外触发
        /// <summary>在角色旁飄出好感度加減分提示（+2 ♥ / -2 💔）</summary>
        public void ShowFavorPopup(int delta, string? label = null) => _fx.ShowFavorPopup(delta, label);

        /// <summary>表情变化。animate=true 且非普通表情时播放对应情绪动作 + 漫画特效，结束后停留在该表情帧。</summary>
        public void SetExpression(string expr, bool animate)
        {
            double now = Now;
            bool sameExpr = expr == _expr;
            _expr = expr;
            _thinking = false;
            _thinkEnterAt = -1;
            _pendingAt = -1;
            _pendingMode = "";
            if (animate && expr != "normal")
            {
                // 同情绪短时间内不重复下蹲弹起 + 爆特效
                if (sameExpr && expr == _lastEmotionActionExpr && (now - _lastEmotionActionAt) < ExprCooldown)
                    return;
                StartEmotionAction(expr, now);
            }
            else
            {
                _mode = ""; _modeIsAction = false; _modeDur = 0; _actionOverlay = "";
                ClearFx();
                Show(expr, "", FadeExpr, now);
                _nextIdleAt = now + IdleAfterActionMin + _rng.NextDouble() * IdleAfterActionSpan;
            }
        }

        /// <summary>AI 思考中：延迟 0.45s 后再托腮思考（「?」循环弹出），避免秒回时画面抽搐；结束后回到当前表情帧。</summary>
        public void SetThinking(bool thinking)
        {
            double now = Now;
            if (thinking)
            {
                if (_thinking) return;
                _thinking = true;
                _thinkEnterAt = now + ThinkDelay;
            }
            else
            {
                if (!_thinking) return;
                _thinking = false;
                _thinkEnterAt = -1;
                if (_mode == "think" && !_modeIsAction)
                {
                    _mode = "";
                    ClearFx();
                    Show(_expr, "", FadeExpr, now);
                    _nextIdleAt = now + IdleAfterActionMin + _rng.NextDouble() * IdleAfterActionSpan;
                }
            }
        }

        /// <summary>应用启动时的招呼：延迟片刻后双帧挥手，避免窗口刚出现动作就演完。</summary>
        public void PlayGreeting(double delay = 0.6)
        {
            if (delay <= 0)
            {
                PlayAction("wave", 2.8, "", Now, withFx: false);
                return;
            }
            _pendingMode = "wave";
            _pendingDur = 2.8;
            _pendingWithFx = false;
            _pendingAt = Now + delay;
        }

        /// <summary>换装完成：等淡入完成后优雅问好（展示新衣服）。</summary>
        public void PlayGreet(double delay = 0.22)
        {
            if (delay <= 0)
            {
                PlayAction("greet", 2.2, "", Now, withFx: false);
                return;
            }
            _pendingMode = "greet";
            _pendingDur = 2.2;
            _pendingWithFx = false;
            _pendingAt = Now + delay;
        }

        /// <summary>单击角色（没有拖动）：普通状态下随机轻互动（不乱冒生气青筋）；情绪状态下在冷却外重演对应动作。</summary>
        public void OnPetClicked()
        {
            double now = Now;
            if (_dipping || _thinking) return;
            if (_modeIsAction && now - _modeStart < 1.0) return;  // 防连点抽搐
            if (_expr != "normal")
            {
                if (_expr == _lastEmotionActionExpr && (now - _lastEmotionActionAt) < 1.5) return;
                StartEmotionAction(_expr, now);
                return;
            }
            string[] pool = { "wave", "greet", "think", "hips", "cheer", "heart" };
            int idx = _rng.Next(pool.Length);
            if (pool[idx] == _lastClickAction)
                idx = (idx + 1 + _rng.Next(pool.Length - 1)) % pool.Length;
            string pick = pool[idx];
            _lastClickAction = pick;
            // 普通单击时，hips 不冒生气青筋，think 不冒问号，避免无端像生气或困惑
            bool withFx = pick == "cheer" || pick == "heart";
            PlayAction(pick, DurationFor(pick), "", now, withFx);
        }

        // ---------------------------------------------------------------- 拖拽
        public void OnDragStart(bool onPet)
        {
            _dragging = true;
            _dragOnPet = onPet;
            _dragMoved = false;
            _dragDx = 0;
            _dragAccum = 0;
        }

        public void OnDragMove(double dx, double dy)
        {
            _dragAccum += Math.Abs(dx) + Math.Abs(dy);
            if (_dragAccum > 3.0) _dragMoved = true;   // 累计位移超过 3px 才算拖动，避免手抖吞掉单击
            _dragDx = _dragDx * 0.5 + dx * 0.5;
        }

        /// <summary>结束拖拽；若没移动且点在角色身上则返回 true，交给调用方区分单击/双击。</summary>
        public bool OnDragEnd()
        {
            if (!_dragging) return false;
            _dragging = false;
            if (_dragMoved)
            {
                _landStart = Now;
                return false;
            }
            return _dragOnPet;
        }

        // ---------------------------------------------------------------- 内部：动作
        private void StartEmotionAction(string expr, double now)
        {
            _lastEmotionActionExpr = expr;
            _lastEmotionActionAt = now;
            switch (expr)
            {
                case "happy":
                    PlayAction("cheer", 2.0, "overlay_happy", now, withFx: true);
                    break;
                case "angry":
                    PlayAction("hips", 2.0, "overlay_angry", now, withFx: true);
                    break;
                case "shy":
                    PlayAction("heart", 2.3, "overlay_shy", now, withFx: true);
                    break;
                case "surprise":
                    _mode = ""; _modeIsAction = true; _modeStart = now; _modeDur = 0.95; _actionOverlay = "";
                    PlayFx("surprise", now);
                    Show("surprise", "", 0.125, now);
                    break;
                case "dislike":
                    _mode = ""; _modeIsAction = true; _modeStart = now; _modeDur = 0.8; _actionOverlay = "";
                    PlayFx("dislike", now);
                    Show("dislike", "", 0.125, now);
                    break;
                default:
                    _mode = ""; _modeIsAction = false; _modeDur = 0; _actionOverlay = "";
                    ClearFx();
                    Show("normal", "", FadeExpr, now);
                    break;
            }
        }

        private void PlayAction(string mode, double dur, string overlay, double now, bool withFx = true)
        {
            _mode = mode;
            _modeIsAction = true;
            _modeStart = now;
            _modeDur = dur;
            _actionOverlay = overlay;
            _thinking = false;
            _thinkEnterAt = -1;
            if (withFx) PlayFx(mode, now);
            else ClearFx();
            if (mode == "wave")
            {
                _waveFrame = 0;
                _waveNextToggle = now + WaveToggle;
            }
            StartDip(FrameForMode(mode), overlay, now);
        }

        private static string FrameForMode(string mode) => mode switch
        {
            "wave" => "pose_wave_1",
            "cheer" => "pose_cheer",
            "think" => "pose_think",
            "greet" => "pose_greet",
            "hips" => "pose_hips",
            "heart" => "pose_heart",
            _ => "normal",
        };

        private static double DurationFor(string mode) => mode switch
        {
            "wave" => 2.8,
            "cheer" => 2.0,
            "think" => 2.4,
            "greet" => 2.2,
            "hips" => 2.0,
            "heart" => 2.3,
            _ => 2.0,
        };

        private void StartDip(string frame, string overlay, double now)
        {
            _dipping = true;
            _dipStart = now;
            _dipSwapped = false;
            _dipFrame = frame;
            _dipOverlay = overlay;
        }

        private void PlayFx(string tag, double now)
        {
            _fxTag = tag;
            _fxStart = now;
            _fx.Play(tag, now);
        }

        private void ClearFx()
        {
            _fxTag = "";
            _fx.Clear();
        }

        // ---------------------------------------------------------------- 每帧驱动
        public void Tick()
        {
            double now = Now;
            double dt = Math.Clamp(now - _lastTick, 0.0, 0.05);
            _lastTick = now;

            // 0) 延迟动作（启动招呼 / 换装问好）与延迟进入思考
            if (_pendingAt >= 0 && now >= _pendingAt && !_dipping && !_fading)
            {
                string pm = _pendingMode;
                double pd = _pendingDur;
                bool pf = _pendingWithFx;
                _pendingAt = -1;
                _pendingMode = "";
                if (!string.IsNullOrEmpty(pm) && !_thinking && !_dragging)
                    PlayAction(pm, pd, "", now, pf);
            }
            if (_thinking && _thinkEnterAt >= 0 && now >= _thinkEnterAt && !_dipping)
            {
                _thinkEnterAt = -1;
                _mode = "think"; _modeIsAction = false; _modeDur = 0; _modeStart = now; _actionOverlay = "";
                PlayFx("think", now);
                StartDip("pose_think", "", now);
            }

            // 1) 挥手双帧：每 280ms 在 pose_wave_1 / pose_wave_2 间切换（110ms 交叉淡入）
            if (_mode == "wave" && !_dipping && now >= _waveNextToggle)
            {
                _waveFrame = 1 - _waveFrame;
                _waveNextToggle = now + WaveToggle;
                Show(_waveFrame == 0 ? "pose_wave_1" : "pose_wave_2", _actionOverlay, FadeWave, now);
            }

            // 2) 下蹲—弹起过场（42% 处瞬间换成动作帧，随后弹起）
            double dipOx = 0, dipOy = 0, dipSx = 1, dipSy = 1;
            if (_dipping)
            {
                double p = (now - _dipStart) / DipDur;
                if (p >= 1.0)
                {
                    if (!_dipSwapped) { _dipSwapped = true; Show(_dipFrame, _dipOverlay, 0, now); }
                    _dipping = false;
                }
                else if (p < 0.42)
                {
                    double t = p / 0.42;
                    dipOy += t * t * 6.6;
                    dipSy *= 1 - t * t * 0.025;
                    dipSx *= 1 + t * t * 0.014;
                }
                else
                {
                    if (!_dipSwapped) { _dipSwapped = true; Show(_dipFrame, _dipOverlay, 0, now); }
                    double t = (p - 0.42) / 0.58;
                    dipOy += (1 - t) * 6.6 - Math.Sin(t * Math.PI) * (1 - t) * 4.2;
                }
            }

            // 3) 动作结束：回到当前表情帧
            if (_modeIsAction && _modeDur > 0 && !_dipping && now - _modeStart >= _modeDur)
            {
                _modeIsAction = false;
                _mode = "";
                _modeDur = 0;
                _actionOverlay = "";
                ClearFx();
                Show(_expr, "", FadeExpr, now);
                _nextIdleAt = now + IdleAfterActionMin + _rng.NextDouble() * IdleAfterActionSpan;
            }

            // 4) 长时间思考（等 AI 回复）时循环弹「?」
            if (_mode == "think" && !_modeIsAction && _fxTag == "think" && now - _fxStart > 1.6)
                PlayFx("think", now);

            // 5) 待机小动作：普通表情空闲 28~50 秒，偶尔托腮 / 叉腰 / 轻问好（纯姿势不带怒气青筋或问号特效）
            if (_mode == "" && !_modeIsAction && !_dipping && !_thinking && !_dragging && _pendingAt < 0 && _expr == "normal"
                && _curFrame == "normal" && !_fading && now >= _nextIdleAt)
            {
                string[] idlePool = { "think", "hips", "greet" };
                int idx = _rng.Next(idlePool.Length);
                if (idlePool[idx] == _lastIdleAction)
                    idx = (idx + 1 + _rng.Next(idlePool.Length - 1)) % idlePool.Length;
                string idle = idlePool[idx];
                _lastIdleAction = idle;
                PlayAction(idle, 2.4, "", now, withFx: false);
                _nextIdleAt = now + IdleMin + _rng.NextDouble() * IdleSpan;
            }

            // 6) 交叉淡入进度
            if (_fading)
            {
                double p = (now - _fadeStart) / _fadeDur;
                if (p >= 1.0)
                {
                    _slots[_fadeSlot].Root.Opacity = 1.0;
                    FinishShow(_fadeSlot);
                }
                else
                {
                    _slots[_fadeSlot].Root.Opacity = p < 0.5 ? 2 * p * p : 1 - Math.Pow(-2 * p + 2, 2) / 2;
                }
            }

            // 7) 零闪烁眨眼：仅当显示的是平静普通表情帧时触发（65ms 合眼 / 90ms 停留 / 90ms 睁开）
            double blinkA = 0;
            bool canBlink = _expr == "normal" && _curFrame == "normal" && _curOverlay == "" && !_dipping && _mode == "";
            if (canBlink)
            {
                if (_blinkStart == 0 && now > _nextBlinkAt) _blinkStart = now;
                if (_blinkStart > 0)
                {
                    double bt = now - _blinkStart;
                    if (bt < 0.065) blinkA = bt / 0.065;
                    else if (bt < 0.155) blinkA = 1.0;
                    else if (bt < 0.245) blinkA = 1.0 - (bt - 0.155) / 0.09;
                    else
                    {
                        blinkA = 0;
                        _blinkStart = 0;
                        _nextBlinkAt = now + 2.8 + _rng.NextDouble() * 2.3;
                    }
                }
            }
            else _blinkStart = 0;
            _blinkOverlay.Opacity = Math.Clamp(blinkA, 0, 1);

            // 8) 整体变换：特效位移/挤压 + 过场 + 落地回弹 + 拖拽倾斜 + 待机呼吸
            double ox = 0, oy = 0, sx = 1, sy = 1, rot = 0;
            double ft = now - _fxStart;
            switch (_fxTag)
            {
                case "angry":
                case "hips":
                    if (ft < 0.42) ox += Math.Sin(ft * 46) * (1 - ft / 0.42) * 4.2;
                    break;
                case "surprise":
                    if (ft < 0.36)
                    {
                        double p = Math.Sin(ft / 0.36 * Math.PI);
                        oy += -p * 12.0;
                        sy *= 1 + p * 0.036;
                        sx *= 1 - p * 0.018;
                    }
                    break;
                case "happy":
                case "cheer":
                    if (ft < 0.65) oy += -Math.Abs(Math.Sin(ft * 9.6)) * (1 - ft / 0.65) * 9.6;
                    break;
                case "dislike":
                    if (ft < 0.45) oy += Math.Sin(ft / 0.45 * Math.PI) * 5.4;
                    break;
                case "shy":
                case "heart":
                    if (ft < 1.2) ox += Math.Sin(ft * 6.5) * (1 - ft / 1.2) * 3.0;
                    break;
                case "greet":
                    if (ft < 0.85) oy += Math.Sin(ft / 0.85 * Math.PI) * 7.2;
                    break;
            }
            ox += dipOx;
            oy += dipOy;
            sx *= dipSx;
            sy *= dipSy;

            // 拖拽落地：挤压回弹
            if (_landStart >= 0)
            {
                double u = (now - _landStart) / LandDur;
                if (u >= 1.0) _landStart = -10;
                else
                {
                    double h = Math.Sin(Math.PI * u);
                    sy *= 1 - 0.055 * h;
                    sx *= 1 + 0.04 * h;
                    oy += 3.0 * h;
                }
            }

            // 拖拽时顺着惯性倾斜，松手回正
            double leanTarget = _dragging ? Math.Clamp(-_dragDx * 12.0, -6.0, 6.0) : 0.0;
            _dragLean += (leanTarget - _dragLean) * 0.22;
            _dragDx *= 0.72;
            rot += _dragLean;

            // 待机呼吸：只在没有动作/特效时轻微起伏
            if (_mode == "" && !_dipping && _fxTag == "")
            {
                double br = Math.Sin(now * 1.9);
                oy += br * 1.2;
                sy *= 1 + br * 0.004;
                rot += Math.Sin(now * 1.15) * 0.25;
            }

            var m = Matrix.Identity;
            m.Scale(sx, sy);
            m.Rotate(rot);
            m.Translate(ox, oy);
            _rootXf.Matrix = m;

            // 9) 漫画情绪特效
            _fx.Tick(now, dt);
        }
    }
}
