using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LiquidIsland.Configuration;
using LiquidIsland.Helpers;

namespace LiquidIsland.Views.Controls;

public partial class LiquidGlassSurface : UserControl
{
    public static readonly DependencyProperty SurfaceCornerRadiusProperty =
        DependencyProperty.Register(nameof(SurfaceCornerRadius), typeof(CornerRadius), typeof(LiquidGlassSurface),
            new PropertyMetadata(new CornerRadius(20)));

    public static readonly DependencyProperty SurfaceContentProperty =
        DependencyProperty.Register(nameof(SurfaceContent), typeof(object), typeof(LiquidGlassSurface));

    private LiquidGlassEffect? _shaderEffect;
    private bool _shaderPaused = true;

    public CornerRadius SurfaceCornerRadius
    {
        get => (CornerRadius)GetValue(SurfaceCornerRadiusProperty);
        set => SetValue(SurfaceCornerRadiusProperty, value);
    }

    public object? SurfaceContent
    {
        get => GetValue(SurfaceContentProperty);
        set => SetValue(SurfaceContentProperty, value);
    }

    public LiquidGlassSurface()
    {
        InitializeComponent();
        if (LiquidGlassEffect.IsShaderAvailable)
        {
            _shaderEffect = new LiquidGlassEffect();
        }
    }

    public void ApplyAppearance(AppSettings settings, bool isDarkTheme, bool isActiveOrAnimating)
    {
        BaseTintBorder.Opacity = Math.Clamp(settings.GlassOpacity, 0.25, 0.98);
        AmbientSheenBorder.Opacity = Math.Clamp(settings.ReflectionIntensity, 0.0, 1.0);
        CursorSpecularBorder.Opacity = settings.ResourceSavingMode
            ? settings.ReflectionIntensity * 0.35
            : settings.ReflectionIntensity;

        bool shouldAttachShader = _shaderEffect is not null
                                  && !settings.ResourceSavingMode
                                  && settings.AnimationQuality != AnimationQuality.Reduced
                                  && isActiveOrAnimating;

        if (shouldAttachShader && _shaderEffect is not null)
        {
            _shaderEffect.ReflectionIntensity = settings.ReflectionIntensity;
            _shaderEffect.RefractionStrength = settings.RefractionStrength;
            _shaderEffect.LightTheme = isDarkTheme ? 0.0 : 1.0;

            try
            {
                _shaderEffect.AccentTint = (Color)ColorConverter.ConvertFromString(settings.AccentColorHex);
            }
            catch { }

            if (_shaderPaused)
            {
                GlassVisualLayers.Effect = _shaderEffect;
                _shaderPaused = false;
            }
        }
        else if (!_shaderPaused)
        {
            // Explicitly detach GPU pixel shader when idle/hidden/resource-saving
            GlassVisualLayers.Effect = null;
            _shaderPaused = true;
        }
    }

    public void UpdateLiquidOpticalUniforms(Point normalizedMouse, double width, double height, double cornerRadius, double sheenPhase, double sheenOpacity)
    {
        double nx = Math.Clamp(normalizedMouse.X, 0.0, 1.0);
        double ny = Math.Clamp(normalizedMouse.Y, 0.0, 1.0);

        SpecularBrush.Center = new Point(nx, ny);
        SpecularBrush.GradientOrigin = new Point(nx, ny);

        MorphSheenBorder.Opacity = Math.Clamp(sheenOpacity, 0.0, 1.0);
        if (sheenOpacity > 0.01)
        {
            MorphSheenBrush.StartPoint = new Point(sheenPhase - 0.55, 0.0);
            MorphSheenBrush.EndPoint = new Point(sheenPhase + 0.55, 0.45);
        }

        if (_shaderEffect is not null && !_shaderPaused && height > 1)
        {
            _shaderEffect.MousePos = new Point(nx, ny);
            _shaderEffect.AspectRatio = Math.Max(0.5, width / height);
            _shaderEffect.CornerRadius = Math.Clamp(cornerRadius / (height * 0.5), 0.05, 1.0);
            _shaderEffect.SheenPhase = sheenPhase;
        }
    }
}
