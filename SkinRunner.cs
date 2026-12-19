using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MoonlightLauncher;

/// <summary>
/// Miniatura da skin da pessoa em pixel art, em cima da barra de carregamento:
/// corre da esquerda para a direita enquanto o jogo carrega e, quando termina, para e dá um tchauzinho.
/// Desenhada em 2D a partir do próprio PNG da skin (cabeça, corpo, braços e pernas, com a segunda camada).
/// Só gasta CPU enquanto está ativa (o relógio liga no começo e desliga no fim).
/// </summary>
internal sealed class SkinRunner : FrameworkElement
{
    private enum Mode { Idle, Run, Wave }

    /// <summary>Altura do boneco em pixels da skin (cabeça 8 + corpo 12 + pernas 12).</summary>
    private const double SpriteH = 32;

    /// <summary>Quantos pixels da tela vale cada pixel da skin (2 = boneco de 64 px de altura).</summary>
    public double Scale { get; set; } = 2;

    /// <summary>Altura que a faixa do boneco precisa ter.</summary>
    public double WantedHeight => SpriteH * Scale + 10;

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _clock = new();
    private readonly Dictionary<string, CroppedBitmap> _crops = new();
    private byte[]? _png;
    private bool _hasSkin;
    private bool _slim;

    private Mode _mode = Mode.Idle;
    private double _pos;            // 0..1: quanto da pista ele já correu
    private double _target;         // para onde a barra diz que ele deve ir
    private bool _finishing;
    private double _phase;          // fase da passada
    private double _waveT;          // segundos de tchau
    private double _last;
    private double _startedAt;
    private TaskCompletionSource? _finishTcs;

    public SkinRunner()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        _timer.Tick += (_, _) => Step();
        Unloaded += (_, _) => _timer.Stop();
    }

    public bool Active => _mode != Mode.Idle;

    // ---------- Skin ----------

    /// <summary>png = arquivo da skin (64×64 ou 64×32); null usa o boneco lunar padrão.</summary>
    public void SetSkin(byte[]? png, bool slim)
    {
        if (_hasSkin && _slim == slim && Same(png, _png)) return;

        byte[] px;
        try { px = png == null ? SkinTools.PlaceholderPixels() : SkinTools.ToPixels(png); }
        catch
        {
            px = SkinTools.PlaceholderPixels();
            png = null;
        }

        var tex = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, px, 64 * 4);
        tex.Freeze();

        _crops.Clear();
        var aw = slim ? 3 : 4;

        // Vista de lado (correndo): só a face do lado direito de cada peça.
        Crop(tex, "head", 0, 8, 8, 8);     Crop(tex, "head2", 32, 8, 8, 8);
        Crop(tex, "body", 16, 20, 4, 12);  Crop(tex, "body2", 16, 36, 4, 12);
        Crop(tex, "armR", 40, 20, 4, 12);  Crop(tex, "armR2", 40, 36, 4, 12);
        Crop(tex, "armL", 32, 52, 4, 12);  Crop(tex, "armL2", 48, 52, 4, 12);
        Crop(tex, "legR", 0, 20, 4, 12);   Crop(tex, "legR2", 0, 36, 4, 12);
        Crop(tex, "legL", 16, 52, 4, 12);  Crop(tex, "legL2", 0, 52, 4, 12);

        // Vista de frente (dando tchau).
        Crop(tex, "fHead", 8, 8, 8, 8);    Crop(tex, "fHead2", 40, 8, 8, 8);
        Crop(tex, "fBody", 20, 20, 8, 12); Crop(tex, "fBody2", 20, 36, 8, 12);
        Crop(tex, "fArmR", 44, 20, aw, 12); Crop(tex, "fArmR2", 44, 36, aw, 12);
        Crop(tex, "fArmL", 36, 52, aw, 12); Crop(tex, "fArmL2", 52, 52, aw, 12);
        Crop(tex, "fLegR", 4, 20, 4, 12);  Crop(tex, "fLegR2", 4, 36, 4, 12);
        Crop(tex, "fLegL", 20, 52, 4, 12); Crop(tex, "fLegL2", 4, 52, 4, 12);

        _png = png;
        _slim = slim;
        _hasSkin = true;
        InvalidateVisual();
    }

    private void Crop(BitmapSource tex, string key, int x, int y, int w, int h)
    {
        var c = new CroppedBitmap(tex, new Int32Rect(x, y, w, h));
        c.Freeze();
        _crops[key] = c;
    }

    private static bool Same(byte[]? a, byte[]? b)
    {
        if (a == null || b == null) return a == null && b == null;
        return a.AsSpan().SequenceEqual(b);
    }

    // ---------- Controle ----------

    /// <summary>Começa a correr do início da barra.</summary>
    public void Begin()
    {
        if (!_hasSkin) SetSkin(null, false);
        _mode = Mode.Run;
        _pos = 0;
        _target = 0;
        _finishing = false;
        _phase = 0;
        _waveT = 0;
        _finishTcs = null;
        _clock.Restart();
        _last = 0;
        _startedAt = 0;
        _timer.Start();
        InvalidateVisual();
    }

    /// <summary>
    /// Diz onde a barra está. fraction 0..1, ou negativo quando o launcher não sabe (barra "correndo sem fim"):
    /// aí ele avança devagar e nunca chega ao fim sozinho.
    /// </summary>
    public void SetProgress(double fraction)
    {
        if (_mode != Mode.Run || _finishing) return;

        double t;
        if (fraction < 0)
        {
            var secs = _clock.Elapsed.TotalSeconds - _startedAt;
            t = 0.85 * (1 - Math.Exp(-secs / 7.0));      // sobe rápido no começo e vai desacelerando
        }
        else t = Math.Clamp(fraction, 0, 1) * 0.95;

        if (t > _target) _target = t;                    // nunca volta para trás
    }

    /// <summary>Corre até o fim da barra, para e dá tchau. A tarefa termina quando o tchau acaba (o boneco continua acenando até Stop).</summary>
    public Task FinishAsync()
    {
        if (_mode == Mode.Idle) return Task.CompletedTask;
        if (_mode == Mode.Wave) return _finishTcs?.Task ?? Task.CompletedTask;

        _finishing = true;
        _target = 1;
        _finishTcs ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _finishTcs.Task;
    }

    public void Stop()
    {
        _mode = Mode.Idle;
        _timer.Stop();
        _finishing = false;
        _finishTcs?.TrySetResult();
        _finishTcs = null;
        InvalidateVisual();
    }

    // ---------- Animação ----------

    private void Step()
    {
        var now = _clock.Elapsed.TotalSeconds;
        var dt = Math.Clamp(now - _last, 0, 0.1);
        _last = now;

        if (_mode == Mode.Run)
        {
            var d = _target - _pos;
            if (d > 0)
            {
                var v = Math.Clamp(d * 3.0, 0, 0.75);                       // largura da barra por segundo
                if (_finishing) v = Math.Max(v, 0.3);                       // na reta final não fica se arrastando
                else if (d > 0.01) v = Math.Max(v, 0.06);
                _pos = Math.Min(_target, _pos + v * dt);
                _phase += dt * (10 + v * 12);
            }
            else _phase += dt * 8;                                          // esperando a barra: corre mais devagar

            if (_finishing && _pos >= 0.999)
            {
                _pos = 1;
                _mode = Mode.Wave;
                _waveT = 0;
            }
        }
        else if (_mode == Mode.Wave)
        {
            _waveT += dt;
            if (_waveT >= 1.7) _finishTcs?.TrySetResult();                  // o tchau terminou: o jogo pode abrir
        }

        InvalidateVisual();
    }

    // ---------- Desenho ----------

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 120 : availableSize.Width, WantedHeight);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (_mode == Mode.Idle || !_hasSkin || ActualWidth < 10) return;

        var s = Scale;
        var maxX = Math.Max(0, ActualWidth - 12 * s);       // sobra espaço à direita para o tchau
        var x = _pos * maxX;
        var feet = ActualHeight - 3;                        // os pés ficam logo em cima da barra

        if (_mode == Mode.Run) DrawRun(dc, x, feet - SpriteH * s, s);
        else DrawWave(dc, x + 4 * s - 8 * s, feet - SpriteH * s, s);
    }

    private void Part(DrawingContext dc, string key, double x, double y, double w, double h, double grow = 0)
    {
        if (_crops.TryGetValue(key, out var c))
            dc.DrawImage(c, new Rect(x - grow, y - grow, w + grow * 2, h + grow * 2));
    }

    private void Limb(DrawingContext dc, string key, double x, double y, double w, double h, double angle, double px, double py)
    {
        dc.PushTransform(new RotateTransform(angle, px, py));
        Part(dc, key, x, y, w, h);
        Part(dc, key + "2", x, y, w, h, 0.25);
        dc.Pop();
    }

    // Vista de lado, virado para a direita.
    private void DrawRun(DrawingContext dc, double px, double py, double s)
    {
        var swing = Math.Sin(_phase) * 52;
        var bounce = -Math.Abs(Math.Sin(_phase)) * 1.4;      // quica um pouco a cada passada
        var lean = 9.0;                                       // inclina o corpo para a frente

        dc.PushTransform(new TranslateTransform(px, py));
        dc.PushTransform(new ScaleTransform(s, s));
        dc.PushTransform(new TranslateTransform(0, bounce));

        // perna e braço do lado de lá
        Limb(dc, "legL", 2, 20, 4, 12, -swing, 4, 20);

        dc.PushTransform(new RotateTransform(lean, 4, 20));
        Limb(dc, "armL", 2, 8, 4, 12, swing * 1.1, 4, 10);
        Part(dc, "body", 2, 8, 4, 12);
        Part(dc, "body2", 2, 8, 4, 12, 0.25);
        Part(dc, "head", 0, 0, 8, 8);
        Part(dc, "head2", 0, 0, 8, 8, 0.5);
        dc.Pop();

        // perna do lado de cá
        Limb(dc, "legR", 2, 20, 4, 12, swing, 4, 20);

        dc.PushTransform(new RotateTransform(lean, 4, 20));
        Limb(dc, "armR", 2, 8, 4, 12, -swing * 1.1, 4, 10);
        dc.Pop();

        dc.Pop(); dc.Pop(); dc.Pop();
    }

    // Vista de frente, com a mão de lá para cá.
    private void DrawWave(DrawingContext dc, double px, double py, double s)
    {
        var aw = _slim ? 3.0 : 4.0;
        var hop = Math.Max(0, Math.Sin(Math.Min(_waveT, 0.4) / 0.4 * Math.PI)) * 3;   // pulinho quando para
        var wave = 142 + Math.Sin(_waveT * 13) * 20;                                    // balança a mão

        dc.PushTransform(new TranslateTransform(px, py));
        dc.PushTransform(new ScaleTransform(s, s));
        dc.PushTransform(new TranslateTransform(0, -hop));

        Part(dc, "fLegR", 4, 20, 4, 12);   Part(dc, "fLegR2", 4, 20, 4, 12, 0.25);
        Part(dc, "fLegL", 8, 20, 4, 12);   Part(dc, "fLegL2", 8, 20, 4, 12, 0.25);

        // braço de baixo (o esquerdo do personagem, à direita de quem vê)
        Part(dc, "fArmL", 12, 8, aw, 12);  Part(dc, "fArmL2", 12, 8, aw, 12, 0.25);

        Part(dc, "fBody", 4, 8, 8, 12);    Part(dc, "fBody2", 4, 8, 8, 12, 0.25);

        // braço levantado, balançando
        dc.PushTransform(new RotateTransform(wave, 4 - aw / 2, 10));
        Part(dc, "fArmR", 4 - aw, 8, aw, 12);  Part(dc, "fArmR2", 4 - aw, 8, aw, 12, 0.25);
        dc.Pop();

        // a cabeça inclina de leve, como quem está feliz
        dc.PushTransform(new RotateTransform(Math.Sin(_waveT * 6.5) * 4, 8, 8));
        Part(dc, "fHead", 4, 0, 8, 8);     Part(dc, "fHead2", 4, 0, 8, 8, 0.5);
        dc.Pop();

        dc.Pop(); dc.Pop(); dc.Pop();
    }
}
