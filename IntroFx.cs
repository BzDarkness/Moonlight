using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SPath = System.Windows.Shapes.Path;

namespace MoonlightLauncher;

// Efeitos depois da abertura: quando a tela de carregamento (StartupSplash.cs) termina, os menus entram em cascata
// e cada um solta brilhinhos (estrelinhas) na hora em que aparece. A janela NÃO treme mais.
public partial class MainWindow
{
    private readonly Random _introRnd = new();

    // ---------- Brilhinhos ----------

    private sealed class Spark
    {
        public required SPath Shape;
        public required ScaleTransform Scale;
        public required RotateTransform Rot;
        public double X, Y, Vx, Vy, Age, Life, Size, Spin, Phase;
    }

    private const int MaxSparks = 160;
    private readonly List<Spark> _sparks = new();
    private readonly Stopwatch _sparkClock = new();
    private long _sparkLast;
    private bool _sparkRunning;

    private static readonly Geometry StarGeo = MakeStar();
    private static readonly Brush[] SparkBrushes =
    {
        Frozen(Color.FromRgb(0xFF, 0xFF, 0xFF)), Frozen(Color.FromRgb(0xFF, 0xFF, 0xFF)),
        Frozen(Color.FromRgb(0xFF, 0xE9, 0xA6)), Frozen(Color.FromRgb(0xFF, 0xC9, 0x4A)),
        Frozen(Color.FromRgb(0xCF, 0xC4, 0xFF))
    };

    private static Geometry MakeStar()
    {
        var g = Geometry.Parse("M0,-1 L0.2,-0.2 L1,0 L0.2,0.2 L0,1 L-0.2,0.2 L-1,0 L-0.2,-0.2 Z");
        g.Freeze();
        return g;
    }

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private async void SparkleBurstAfter(FrameworkElement el, int delayMs, int count)
    {
        await Task.Delay(delayMs);
        SparkleBurst(el, count);
    }

    // Solta estrelinhas em cima de um menu (no lugar em que ele está aparecendo).
    private void SparkleBurst(FrameworkElement el, int count)
    {
        try
        {
            if (!el.IsVisible || el.ActualWidth < 2 || el.ActualHeight < 2 || IntroSparkles.ActualWidth < 2) return;
            if (Perf.Light) return;   // modo leve: sem brilhinhos
            count = Math.Min(count, MaxSparks - _sparks.Count);
            if (count <= 0) return;

            var origin = el.TransformToVisual(IntroSparkles).Transform(new Point(0, 0));
            for (var i = 0; i < count; i++)
            {
                var x = origin.X + _introRnd.NextDouble() * el.ActualWidth;
                var y = origin.Y + _introRnd.NextDouble() * el.ActualHeight;
                var ang = _introRnd.NextDouble() * Math.PI * 2;
                var speed = 25 + _introRnd.NextDouble() * 65;

                var scale = new ScaleTransform(0.01, 0.01);
                var rot = new RotateTransform(_introRnd.NextDouble() * 90);
                var group = new TransformGroup();
                group.Children.Add(scale);
                group.Children.Add(rot);

                var shape = new SPath
                {
                    Data = StarGeo,
                    Fill = SparkBrushes[_introRnd.Next(SparkBrushes.Length)],
                    IsHitTestVisible = false,
                    RenderTransform = group
                };
                Canvas.SetLeft(shape, x);
                Canvas.SetTop(shape, y);
                IntroSparkles.Children.Add(shape);

                _sparks.Add(new Spark
                {
                    Shape = shape, Scale = scale, Rot = rot,
                    X = x, Y = y,
                    Vx = Math.Cos(ang) * speed, Vy = Math.Sin(ang) * speed - 14,
                    Life = 0.7 + _introRnd.NextDouble() * 0.6,
                    Size = 7 + _introRnd.NextDouble() * 9,
                    Spin = (_introRnd.NextDouble() * 2 - 1) * 160,
                    Phase = _introRnd.NextDouble() * 6.28
                });
            }

            if (!_sparkRunning)
            {
                _sparkRunning = true;
                _sparkClock.Restart();
                _sparkLast = 0;
                CompositionTarget.Rendering += SparkTick;
            }
        }
        catch (Exception ex) { LauncherLog.Write("Os brilhinhos da abertura falharam", ex); }
    }

    private void SparkTick(object? sender, EventArgs e)
    {
        var now = _sparkClock.ElapsedMilliseconds;
        var dt = Math.Min(0.05, (now - _sparkLast) / 1000.0);
        _sparkLast = now;

        for (var i = _sparks.Count - 1; i >= 0; i--)
        {
            var k = _sparks[i];
            k.Age += dt;
            var p = k.Age / k.Life;
            if (p >= 1)
            {
                IntroSparkles.Children.Remove(k.Shape);
                _sparks.RemoveAt(i);
                continue;
            }

            k.X += k.Vx * dt;
            k.Y += k.Vy * dt;
            k.Vx *= 0.985;
            k.Vy *= 0.985;

            var twinkle = 0.85 + 0.15 * Math.Sin(k.Age * 28 + k.Phase);
            var sc = Math.Max(0.01, k.Size / 2 * Math.Sin(Math.PI * Math.Sqrt(p)) * twinkle); // nasce rápido e some devagar
            k.Scale.ScaleX = sc;
            k.Scale.ScaleY = sc;
            k.Rot.Angle += k.Spin * dt;
            Canvas.SetLeft(k.Shape, k.X);
            Canvas.SetTop(k.Shape, k.Y);
        }

        if (_sparks.Count == 0)
        {
            CompositionTarget.Rendering -= SparkTick;
            _sparkRunning = false;
            _sparkClock.Stop();
        }
    }
}
