using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace SmartDesktopPet
{
    /// <summary>
    /// 漫画情绪特效层（移植自 Downloads/live2d_4_6_6_studio.html 的 drawComicOverlays / spawnParticles）：
    /// 柔光闪屏、星星粒子（happy/cheer）、爱心粒子（shy/heart）、放射线 +「!」（surprise）、
    /// 青筋符号（angry/hips）、汗线（dislike）、「?」（think）。
    /// 坐标沿用 Studio 的 560 画布（参考帧 1024 缩到 560），映射到桌宠 600×336 特效层：
    /// x' = 132 + x*0.6，y' = y*0.6（角色图像显示为 336×336，水平居中于 600 宽）。
    /// </summary>
    internal sealed class PetFx
    {
        private const double K = 0.6;        // 560 -> 336
        private const double OffX = 132.0;   // (600 - 336) / 2

        private sealed class Particle
        {
            public string Kind = "";
            public Path El = null!;
            public MatrixTransform Xf = null!;
            public double X, Y, Vx, Vy, Size, Life, Age, Ang, Len;
        }

        private sealed class FloatingBadge
        {
            public FrameworkElement El = null!;
            public TranslateTransform Move = null!;
            public ScaleTransform Scale = null!;
            public double StartX, StartY, Age, Life;
        }

        private readonly Canvas _canvas;
        private readonly Random _rng = new Random();
        private readonly List<Particle> _particles = new();
        private readonly List<FloatingBadge> _badges = new();

        private readonly Rectangle _flash;
        private readonly GradientStop _flashStop0;
        private readonly Path _anger, _sweat, _bang, _quest;
        private readonly Geometry _angerGeom, _bangGeom, _questGeom, _starGeom, _heartGeom;
        private readonly Point _angerC, _bangC, _questC;

        private string _tag = "";
        private double _t0;

        public PetFx(Canvas canvas)
        {
            _canvas = canvas;

            // 柔光闪屏：径向渐变椭圆，中心在 Studio (262,232)、半径 200
            _flashStop0 = new GradientStop(Colors.Transparent, 0);
            var stop1 = new GradientStop(Colors.Transparent, 1);
            var cx = Mx(262) / 600.0;
            var cy = My(232) / 336.0;
            var brush = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.RelativeToBoundingBox,
                Center = new Point(cx, cy),
                GradientOrigin = new Point(cx, cy),
                RadiusX = 200 * K / 600.0,
                RadiusY = 200 * K / 336.0,
            };
            brush.GradientStops.Add(_flashStop0);
            brush.GradientStops.Add(stop1);
            _flash = new Rectangle { Width = 600, Height = 336, Fill = brush, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            _canvas.Children.Add(_flash);

            // 青筋符号（四个 1/4 弧）
            _angerGeom = BuildAnger();
            _angerC = CenterOf(_angerGeom);
            _anger = MakeStrokePath(_angerGeom, Color.FromRgb(0xEF, 0x44, 0x44), 6 * K);

            // 汗线（每帧按 slide 重算长度）
            _sweat = MakeStrokePath(BuildSweat(0), Color.FromRgb(0x81, 0x8C, 0xF8), 4 * K);

            // 「!」「?」描边文字
            _bangGeom = BuildText("!", 62 * K);
            _bangC = CenterOf(_bangGeom);
            _bang = MakeTextPath(_bangGeom, Color.FromRgb(0xFD, 0xE0, 0x47), Color.FromRgb(0x11, 0x18, 0x27), 9 * K);

            _questGeom = BuildText("?", 50 * K);
            _questC = CenterOf(_questGeom);
            _quest = MakeTextPath(_questGeom, Color.FromRgb(0xA5, 0xB4, 0xFC), Color.FromRgb(0x11, 0x18, 0x27), 7 * K);

            _starGeom = BuildStar();
            _heartGeom = BuildHeart();
        }

        private static double Mx(double x) => OffX + x * K;
        private static double My(double y) => y * K;

        // ---------------------------------------------------------------- 公开接口
        public void Play(string tag, double now)
        {
            _tag = tag;
            _t0 = now;
            ClearParticles();
            HideStatics();
            Spawn(tag);
        }

        public void Clear()
        {
            _tag = "";
            ClearParticles();
            HideStatics();
        }

        /// <summary>在角色旁飄出好感度變化提示（例如 +2 ♥ 或 -2 💔）</summary>
        public void ShowFavorPopup(int delta, string? label = null)
        {
            string text = !string.IsNullOrWhiteSpace(label)
                ? label
                : delta > 0
                    ? $"+{delta} ♥"
                    : delta < 0
                        ? $"{delta} 💔"
                        : "±0";

            bool positive = delta > 0;
            bool negative = delta < 0;

            Color bgColor = positive
                ? Color.FromArgb(0xEC, 0xFF, 0xF0, 0xF6)
                : negative
                    ? Color.FromArgb(0xEC, 0xFE, 0xE2, 0xE2)
                    : Color.FromArgb(0xEC, 0xF3, 0xF4, 0xF6);
            Color borderColor = positive
                ? Color.FromRgb(0xEC, 0x48, 0x99)
                : negative
                    ? Color.FromRgb(0xEF, 0x44, 0x44)
                    : Color.FromRgb(0x9C, 0xA3, 0xAF);
            Color fgColor = positive
                ? Color.FromRgb(0xBE, 0x18, 0x5D)
                : negative
                    ? Color.FromRgb(0xB9, 0x1C, 0x1C)
                    : Color.FromRgb(0x4B, 0x55, 0x63);

            var border = new Border
            {
                Background = new SolidColorBrush(bgColor),
                BorderBrush = new SolidColorBrush(borderColor),
                BorderThickness = new Thickness(1.6),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 4, 10, 4),
                IsHitTestVisible = false,
                Child = new TextBlock
                {
                    Text = text,
                    FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                    FontSize = 13,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(fgColor)
                }
            };

            var move = new TranslateTransform();
            var scale = new ScaleTransform(0.6, 0.6);
            var tg = new TransformGroup();
            tg.Children.Add(scale);
            tg.Children.Add(move);
            border.RenderTransformOrigin = new Point(0.5, 0.5);
            border.RenderTransform = tg;

            double startX = Mx(330 + (_rng.NextDouble() - 0.5) * 40);
            double startY = My(165 + (_rng.NextDouble() - 0.5) * 20);
            Canvas.SetLeft(border, startX);
            Canvas.SetTop(border, startY);
            _canvas.Children.Add(border);

            _badges.Add(new FloatingBadge
            {
                El = border,
                Move = move,
                Scale = scale,
                StartX = startX,
                StartY = startY,
                Age = 0,
                Life = 1.65
            });

            if (positive)
            {
                for (int i = 0; i < Math.Min(6, 2 + delta); i++)
                {
                    AddParticle("heart", 262 + (_rng.NextDouble() - 0.5) * 140, 210 + (_rng.NextDouble() - 0.5) * 50,
                        (_rng.NextDouble() - 0.5) * 24, -42 - _rng.NextDouble() * 32,
                        9 + _rng.NextDouble() * 7, 0.95 + _rng.NextDouble() * 0.35,
                        i % 2 == 0 ? Color.FromRgb(0xF4, 0x72, 0xB6) : Color.FromRgb(0xFB, 0x71, 0x85), 0, 0);
                }
            }
            else if (negative)
            {
                for (int i = 0; i < 4; i++)
                {
                    AddParticle("star", 262 + (_rng.NextDouble() - 0.5) * 100, 175 + (_rng.NextDouble() - 0.5) * 35,
                        (_rng.NextDouble() - 0.5) * 65, -25 + _rng.NextDouble() * 20,
                        7 + _rng.NextDouble() * 5, 0.65 + _rng.NextDouble() * 0.25,
                        i % 2 == 0 ? Color.FromRgb(0xEF, 0x44, 0x44) : Color.FromRgb(0x64, 0x74, 0x8B), 0, 0);
                }
            }
        }

        public void Tick(double now, double dt)
        {
            double ft = now - _t0;

            // 柔光
            Color? fc = FlashColor(_tag);
            if (fc.HasValue && ft < 0.36)
            {
                double a = (1 - ft / 0.36) * 0.14;
                var c = fc.Value;
                _flashStop0.Color = Color.FromArgb((byte)Math.Clamp(a * 255.0, 0, 255), c.R, c.G, c.B);
                _flash.Visibility = Visibility.Visible;
            }
            else _flash.Visibility = Visibility.Collapsed;

            // 青筋（angry / hips）
            if ((_tag == "angry" || _tag == "hips") && ft < 1.35)
            {
                double pop = ft < 0.15 ? ft / 0.15 * 1.25 : 1.0;
                double fade = ft > 1.0 ? 1 - (ft - 1.0) / 0.35 : 1.0;
                Place(_anger, _angerC, K * pop, 0, Mx(158), My(155));
                _anger.Opacity = Math.Clamp(fade, 0, 1);
                _anger.Visibility = Visibility.Visible;
            }
            else _anger.Visibility = Visibility.Collapsed;

            // 汗线（dislike）
            if (_tag == "dislike" && ft < 1.6)
            {
                double slide = Math.Min(1.0, ft / 0.35);
                double fade = ft > 1.2 ? 1 - (ft - 1.2) / 0.4 : 0.85;
                var g = BuildSweat(slide);
                _sweat.Data = g;
                Place(_sweat, CenterOf(g), K, 0, OffX, 0);
                _sweat.Opacity = Math.Clamp(fade, 0, 1);
                _sweat.Visibility = Visibility.Visible;
            }
            else _sweat.Visibility = Visibility.Collapsed;

            // 「!」（surprise）
            if (_tag == "surprise" && ft < 0.95)
            {
                double pop = ft < 0.14 ? ft / 0.14 * 1.28 : 1.0;
                double fade = ft > 0.65 ? 1 - (ft - 0.65) / 0.3 : 1.0;
                Place(_bang, _bangC, pop, 10.3, Mx(400), My(145));
                _bang.Opacity = Math.Clamp(fade, 0, 1);
                _bang.Visibility = Visibility.Visible;
            }
            else _bang.Visibility = Visibility.Collapsed;

            // 「?」（think）
            if (_tag == "think" && ft < 1.5)
            {
                double fade = ft > 1.15 ? 1 - (ft - 1.15) / 0.35 : 1.0;
                Place(_quest, _questC, 1.0, 0, Mx(132), My(148 + Math.Sin(ft * 5) * 4));
                _quest.Opacity = Math.Clamp(fade, 0, 1);
                _quest.Visibility = Visibility.Visible;
            }
            else _quest.Visibility = Visibility.Collapsed;

            // 粒子
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    _canvas.Children.Remove(p.El);
                    _particles.RemoveAt(i);
                    continue;
                }
                double k = p.Age / p.Life;
                p.El.Opacity = Math.Max(0, 1 - k * k);
                if (p.Kind == "star")
                {
                    p.X += p.Vx * dt;
                    p.Y += p.Vy * dt;
                    p.Vy += 35 * dt;
                    double r = p.Size * K * (0.6 + Math.Sin(k * Math.PI) * 0.5);
                    SetParticleXf(p, r, 0, 0);
                }
                else if (p.Kind == "heart")
                {
                    p.X += p.Vx * dt + Math.Sin(p.Age * 5) * 0.4;
                    p.Y += p.Vy * dt;
                    SetParticleXf(p, p.Size * K, 0, 0);
                }
                else // ray：放射线随时间向外扩散
                {
                    double r = k * 0.35;
                    double c = Math.Cos(p.Ang), s = Math.Sin(p.Ang);
                    p.El.Data = new LineGeometry(new Point(c * r * 80, s * r * 80), new Point(c * (r * 80 + p.Len), s * (r * 80 + p.Len)));
                    SetParticleXf(p, K, 0, 0);
                }
            }

            // 飄浮好感度提示動畫
            for (int i = _badges.Count - 1; i >= 0; i--)
            {
                var b = _badges[i];
                b.Age += dt;
                if (b.Age >= b.Life)
                {
                    _canvas.Children.Remove(b.El);
                    _badges.RemoveAt(i);
                    continue;
                }
                double k = b.Age / b.Life;
                double pop = b.Age < 0.16
                    ? 0.6 + (b.Age / 0.16) * 0.55
                    : b.Age < 0.28
                        ? 1.15 - ((b.Age - 0.16) / 0.12) * 0.15
                        : 1.0;
                b.Scale.ScaleX = pop;
                b.Scale.ScaleY = pop;
                b.Move.Y = -48.0 * (1 - Math.Pow(1 - k, 2.2));
                b.El.Opacity = k < 0.68 ? 1.0 : Math.Max(0, 1.0 - (k - 0.68) / 0.32);
            }
        }

        // ---------------------------------------------------------------- 粒子
        private void Spawn(string tag)
        {
            if (tag == "happy" || tag == "cheer")
            {
                for (int i = 0; i < 10; i++)
                {
                    double ang = Math.PI * 2 * i / 10 + (_rng.NextDouble() - 0.5) * 0.4;
                    double dist = 105 + _rng.NextDouble() * 50;
                    AddParticle("star", 262 + Math.Cos(ang) * dist * 0.85, 205 + Math.Sin(ang) * dist * 0.65,
                        Math.Cos(ang) * (24 + _rng.NextDouble() * 26), Math.Sin(ang) * (16 + _rng.NextDouble() * 20) - 22,
                        9 + _rng.NextDouble() * 10, 0.78 + _rng.NextDouble() * 0.35,
                        i % 2 == 0 ? Color.FromRgb(0xFD, 0xE0, 0x47) : Color.FromRgb(0xA7, 0xF3, 0xD0), 0, 0);
                }
            }
            else if (tag == "shy" || tag == "heart")
            {
                for (int i = 0; i < 7; i++)
                {
                    AddParticle("heart", 170 + _rng.NextDouble() * 195, 215 + _rng.NextDouble() * 65,
                        (_rng.NextDouble() - 0.5) * 16, -34 - _rng.NextDouble() * 28,
                        10 + _rng.NextDouble() * 8, 1.05 + _rng.NextDouble() * 0.4,
                        i % 2 == 0 ? Color.FromRgb(0xF4, 0x72, 0xB6) : Color.FromRgb(0xFD, 0xA4, 0xAF), 0, 0);
                }
            }
            else if (tag == "surprise")
            {
                for (int i = 0; i < 8; i++)
                {
                    double ang = -Math.PI * 0.85 + Math.PI * 0.7 * i / 7;
                    AddParticle("ray", 262 + Math.Cos(ang) * 145, 168 + Math.Sin(ang) * 100, 0, 0, 0, 0.48,
                        Color.FromRgb(0xFD, 0xE6, 0x8A), ang, 22 + _rng.NextDouble() * 12);
                }
            }
        }

        private void AddParticle(string kind, double x, double y, double vx, double vy, double size, double life, Color color, double ang, double len)
        {
            Path el;
            if (kind == "star") el = new Path { Data = _starGeom, Fill = new SolidColorBrush(color) };
            else if (kind == "heart") el = new Path { Data = _heartGeom, Fill = new SolidColorBrush(color) };
            else el = new Path
            {
                Stroke = new SolidColorBrush(color),
                StrokeThickness = 4.5 * K,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Data = new LineGeometry(new Point(0, 0), new Point(0, 0)),
            };
            var xf = new MatrixTransform();
            el.RenderTransform = xf;
            el.IsHitTestVisible = false;
            _canvas.Children.Add(el);
            _particles.Add(new Particle { Kind = kind, El = el, Xf = xf, X = x, Y = y, Vx = vx, Vy = vy, Size = size, Life = life, Age = 0, Ang = ang, Len = len });
        }

        private void ClearParticles()
        {
            foreach (var p in _particles) _canvas.Children.Remove(p.El);
            _particles.Clear();
        }

        private void HideStatics()
        {
            _flash.Visibility = Visibility.Collapsed;
            _anger.Visibility = Visibility.Collapsed;
            _sweat.Visibility = Visibility.Collapsed;
            _bang.Visibility = Visibility.Collapsed;
            _quest.Visibility = Visibility.Collapsed;
        }

        private static void SetParticleXf(Particle p, double scale, double rotDeg, double tx = 0, double ty = 0)
        {
            var m = Matrix.Identity;
            m.Scale(scale, scale);
            m.Rotate(rotDeg);
            m.Translate(Mx(p.X) + tx, My(p.Y) + ty);
            p.Xf.Matrix = m;
        }

        // ---------------------------------------------------------------- 静态符号
        private static Color? FlashColor(string tag) => tag switch
        {
            "angry" or "hips" => Color.FromRgb(248, 113, 113),
            "shy" or "heart" => Color.FromRgb(244, 114, 182),
            "dislike" => Color.FromRgb(96, 165, 250),
            "happy" or "cheer" or "surprise" => Color.FromRgb(253, 224, 71),
            _ => null,
        };

        private static void Place(Shape path, Point center, double scale, double rotDeg, double tx, double ty)
        {
            var m = Matrix.Identity;
            m.Translate(-center.X, -center.Y);
            m.Scale(scale, scale);
            m.Rotate(rotDeg);
            m.Translate(tx, ty);
            ((MatrixTransform)path.RenderTransform).Matrix = m;
        }

        private Path MakeStrokePath(Geometry geom, Color color, double thickness)
        {
            var p = new Path
            {
                Data = geom,
                Stroke = new SolidColorBrush(color),
                StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                RenderTransform = new MatrixTransform(),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
            };
            _canvas.Children.Add(p);
            return p;
        }

        private Path MakeTextPath(Geometry geom, Color fill, Color stroke, double thickness)
        {
            var p = new Path
            {
                Data = geom,
                Fill = new SolidColorBrush(fill),
                Stroke = new SolidColorBrush(stroke),
                StrokeThickness = thickness,
                StrokeLineJoin = PenLineJoin.Round,
                RenderTransform = new MatrixTransform(),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
            };
            _canvas.Children.Add(p);
            return p;
        }

        // ---------------------------------------------------------------- 几何构造（Studio 坐标）
        private static Point CenterOf(Geometry g)
        {
            Rect b = g.Bounds;
            return new Point(b.X + b.Width / 2, b.Y + b.Height / 2);
        }

        private static Geometry BuildStar()
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                for (int i = 0; i < 8; i++)
                {
                    double r = i % 2 == 0 ? 1.0 : 0.3;
                    double a = i * Math.PI / 4;
                    var pt = new Point(Math.Cos(a) * r, Math.Sin(a) * r);
                    if (i == 0) ctx.BeginFigure(pt, true, true);
                    else ctx.LineTo(pt, true, false);
                }
            }
            g.Freeze();
            return g;
        }

        private static Geometry BuildHeart()
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(0, 0.35), true, true);
                ctx.BezierTo(new Point(-1, -0.45), new Point(-0.6, -1.1), new Point(0, -0.45), true, false);
                ctx.BezierTo(new Point(0.6, -1.1), new Point(1, -0.45), new Point(0, 0.35), true, false);
            }
            g.Freeze();
            return g;
        }

        private static Geometry BuildAnger()
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                for (int i = 0; i < 4; i++)
                {
                    double a = i * Math.PI / 2;
                    double c = Math.Cos(a), s = Math.Sin(a);
                    Point R(double x, double y) => new Point(x * c - y * s, x * s + y * c);
                    ctx.BeginFigure(R(7, -19), false, false);
                    ctx.QuadraticBezierTo(R(9, -9), R(19, -7), true, false);
                }
            }
            g.Freeze();
            return g;
        }

        private static Geometry BuildSweat(double slide)
        {
            double[] xs = { 144, 161, 178, 360, 376 };
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                for (int i = 0; i < xs.Length; i++)
                {
                    double h = (i % 2 == 0 ? 56 : 38) * slide;
                    double y0 = 112 + i * 3;
                    ctx.BeginFigure(new Point(xs[i], y0), false, false);
                    ctx.LineTo(new Point(xs[i], y0 + h), true, false);
                }
            }
            return g;
        }

        private static Geometry BuildText(string text, double size)
        {
            var tf = new Typeface(new System.Windows.Media.FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal);
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, tf, size, System.Windows.Media.Brushes.Black, 1.0);
            return ft.BuildGeometry(new Point(0, 0));
        }
    }
}
