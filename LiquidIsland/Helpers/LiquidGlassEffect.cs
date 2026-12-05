using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace LiquidIsland.Helpers;

/// <summary>
/// WPF ShaderEffect wrapper for Assets/Shaders/LiquidGlassEffect.ps.
/// Gracefully reports IsShaderCompiled=false when the optional .ps binary has not been
/// compiled with fxc.exe so the surface cleanly uses its multi-layer WPF specular/rim fallback.
/// </summary>
public sealed class LiquidGlassEffect : ShaderEffect
{
    private static readonly PixelShader? SharedShader = TryLoadCompiledShader();

    public static bool IsShaderAvailable => SharedShader is not null;

    public static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty(nameof(Input), typeof(LiquidGlassEffect), 0);

    public static readonly DependencyProperty MousePosProperty =
        DependencyProperty.Register(nameof(MousePos), typeof(Point), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(new Point(0.5, 0.2), PixelShaderConstantCallback(0)));

    public static readonly DependencyProperty AspectRatioProperty =
        DependencyProperty.Register(nameof(AspectRatio), typeof(double), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(4.0, PixelShaderConstantCallback(1)));

    public static readonly DependencyProperty CornerRadiusProperty =
        DependencyProperty.Register(nameof(CornerRadius), typeof(double), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(0.95, PixelShaderConstantCallback(2)));

    public static readonly DependencyProperty RefractionStrengthProperty =
        DependencyProperty.Register(nameof(RefractionStrength), typeof(double), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(0.014, PixelShaderConstantCallback(3)));

    public static readonly DependencyProperty ReflectionIntensityProperty =
        DependencyProperty.Register(nameof(ReflectionIntensity), typeof(double), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(0.72, PixelShaderConstantCallback(4)));

    public static readonly DependencyProperty SheenPhaseProperty =
        DependencyProperty.Register(nameof(SheenPhase), typeof(double), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(-0.5, PixelShaderConstantCallback(5)));

    public static readonly DependencyProperty LightThemeProperty =
        DependencyProperty.Register(nameof(LightTheme), typeof(double), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(0.0, PixelShaderConstantCallback(6)));

    public static readonly DependencyProperty AccentTintProperty =
        DependencyProperty.Register(nameof(AccentTint), typeof(Color), typeof(LiquidGlassEffect),
            new UIPropertyMetadata(Color.FromRgb(122, 184, 255), PixelShaderConstantCallback(7)));

    public LiquidGlassEffect()
    {
        if (SharedShader is not null)
        {
            PixelShader = SharedShader;
            UpdateShaderValue(InputProperty);
            UpdateShaderValue(MousePosProperty);
            UpdateShaderValue(AspectRatioProperty);
            UpdateShaderValue(CornerRadiusProperty);
            UpdateShaderValue(RefractionStrengthProperty);
            UpdateShaderValue(ReflectionIntensityProperty);
            UpdateShaderValue(SheenPhaseProperty);
            UpdateShaderValue(LightThemeProperty);
            UpdateShaderValue(AccentTintProperty);
        }
    }

    public Brush Input
    {
        get => (Brush)GetValue(InputProperty);
        set => SetValue(InputProperty, value);
    }

    public Point MousePos
    {
        get => (Point)GetValue(MousePosProperty);
        set => SetValue(MousePosProperty, value);
    }

    public double AspectRatio
    {
        get => (double)GetValue(AspectRatioProperty);
        set => SetValue(AspectRatioProperty, value);
    }

    public double CornerRadius
    {
        get => (double)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public double RefractionStrength
    {
        get => (double)GetValue(RefractionStrengthProperty);
        set => SetValue(RefractionStrengthProperty, value);
    }

    public double ReflectionIntensity
    {
        get => (double)GetValue(ReflectionIntensityProperty);
        set => SetValue(ReflectionIntensityProperty, value);
    }

    public double SheenPhase
    {
        get => (double)GetValue(SheenPhaseProperty);
        set => SetValue(SheenPhaseProperty, value);
    }

    public double LightTheme
    {
        get => (double)GetValue(LightThemeProperty);
        set => SetValue(LightThemeProperty, value);
    }

    public Color AccentTint
    {
        get => (Color)GetValue(AccentTintProperty);
        set => SetValue(AccentTintProperty, value);
    }

    private static PixelShader? TryLoadCompiledShader()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/LiquidIsland;component/Assets/Shaders/LiquidGlassEffect.ps", UriKind.Absolute);
            var streamInfo = Application.GetResourceStream(uri);
            if (streamInfo?.Stream is null) return null;

            var shader = new PixelShader();
            shader.SetStreamSource(streamInfo.Stream);
            shader.Freeze();
            return shader;
        }
        catch
        {
            return null;
        }
    }
}
