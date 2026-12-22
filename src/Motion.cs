using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace SnapSink
{
    static class Motion
    {
        /// <summary>Follows the Windows "animation effects" setting.</summary>
        public static bool Enabled => SystemParameters.ClientAreaAnimation;

        static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };
        static readonly IEasingFunction In = new CubicEase { EasingMode = EasingMode.EaseIn };

        static DoubleAnimation Run(double from, double to, int ms, IEasingFunction ease, int delay = 0) =>
            new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease, BeginTime = TimeSpan.FromMilliseconds(delay) };

        public static void Rise(UIElement e)
        {
            if (e == null || !Enabled) return;
            var move = new TranslateTransform();
            e.RenderTransform = move;
            e.BeginAnimation(UIElement.OpacityProperty, Run(0, 1, 180, Out));
            move.BeginAnimation(TranslateTransform.YProperty, Run(10, 0, 220, Out));
        }

        public static void SlideIn(UIElement e)
        {
            if (!Enabled) return;
            e.BeginAnimation(UIElement.OpacityProperty, Run(0, 1, 180, Out));
            ((TranslateTransform)e.RenderTransform).BeginAnimation(TranslateTransform.XProperty, Run(16, 0, 220, Out));
        }

        public static void Flash(UIElement e)
        {
            var show = new DoubleAnimationUsingKeyFrames();
            show.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(Enabled ? 140 : 0)));
            show.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(3200)));
            show.KeyFrames.Add(new LinearDoubleKeyFrame(0, TimeSpan.FromMilliseconds(Enabled ? 3500 : 3200)));
            e.BeginAnimation(UIElement.OpacityProperty, show);
        }

        /// <summary>The card leaves the list at once; a picture of it finishes the motion on the layer above.</summary>
        static RenderTargetBitmap Snapshot(FrameworkElement card)
        {
            var dpi = VisualTreeHelper.GetDpi(card);
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
                dc.DrawRectangle(new VisualBrush(card) { Stretch = Stretch.None }, null, new Rect(card.RenderSize));
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(card.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(card.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            bmp.Render(drawing);
            return bmp;
        }

        static Rectangle Place(Canvas layer, Brush fill, Point at, double width, double height)
        {
            var r = new Rectangle { Width = width, Height = height, Fill = fill, RenderTransformOrigin = new Point(0.5, 0.5) };
            Canvas.SetLeft(r, at.X);
            Canvas.SetTop(r, at.Y);
            layer.Children.Add(r);
            return r;
        }

        public static void Shred(FrameworkElement card, Canvas layer)
        {
            const int strips = 10;
            var picture = Snapshot(card);
            var at = card.TranslatePoint(new Point(), layer);
            var width = card.ActualWidth / strips;
            for (var i = 0; i < strips; i++)
            {
                var brush = new ImageBrush(picture) { Viewbox = new Rect((double)i / strips, 0, 1.0 / strips, 1), Stretch = Stretch.Fill };
                var strip = Place(layer, brush, new Point(at.X + i * width, at.Y), width - 1, card.ActualHeight);
                var move = new TranslateTransform();
                var turn = new RotateTransform();
                strip.RenderTransform = new TransformGroup { Children = { turn, move } };
                var delay = i * 14;
                move.BeginAnimation(TranslateTransform.YProperty, Run(0, 90 + i * 37 % 5 * 22, 520, In, delay));
                turn.BeginAnimation(RotateTransform.AngleProperty, Run(0, i % 2 == 0 ? 3 : -3, 520, In, delay));
                var fade = Run(1, 0, 320, In, delay + 200);
                fade.Completed += (_, __) => layer.Children.Remove(strip);
                strip.BeginAnimation(UIElement.OpacityProperty, fade);
            }
        }

        public static void Shrink(FrameworkElement card)
        {
            var layer = ((MainWindow)Window.GetWindow(card)).shredder;
            var ghost = Place(layer, new ImageBrush(Snapshot(card)), card.TranslatePoint(new Point(), layer), card.ActualWidth, card.ActualHeight);
            var scale = new ScaleTransform();
            ghost.RenderTransform = scale;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Run(1, 0.8, 200, In));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Run(1, 0.8, 200, In));
            var fade = Run(1, 0, 200, In);
            fade.Completed += (_, __) => layer.Children.Remove(ghost);
            ghost.BeginAnimation(UIElement.OpacityProperty, fade);
        }
    }
}
