using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using LiquidIsland.Configuration;
using LiquidIsland.Helpers;

namespace LiquidIsland.Views.Controls;

/// <summary>
/// Lookless WPF ContentControl rendering the multi-layered Liquid Glass surface via its ControlTemplate
/// in Themes/Controls.xaml. Because it is not a XAML-backed UserControl, it does NOT introduce an inner
/// XAML NameScope — all x:Name elements placed inside SurfaceContent (or Content) register cleanly in
/// the host Window's NameScope without MC3093 errors.
/// </summary>
[ContentProperty(nameof(SurfaceContent))]
[TemplatePart(Name = PartGlassVisualLayers, Type = typeof(Grid))]
[TemplatePart(Name = PartBaseTintBorder, Type = typeof(Border))]
[TemplatePart(Name = PartAmbientSheenBorder, Type = typeof(Border))]
[TemplatePart(Name = PartCursorSpecularBorder, Type = typeof(Border))]
[TemplatePart(Name = PartMorphSheenBorder, Type = typeof(Border))]
public class LiquidGlassSurface : ContentControl
{
    private const string PartGlassVisualLayers = "PART_GlassVisualLayers";
    private const string PartBaseTintBorder = "PART_BaseTintBorder";
    private const string PartAmbientSheenBorder = "PART_AmbientSheenBorder";
    private const string PartCursorSpecularBorder = "PART_CursorSpecularBorder";
    private const string PartMorphSheenBorder = "PART_MorphSheenBorder";

    public static readonly DependencyProperty SurfaceCornerRadiusProperty =
        DependencyProperty.Register(
            nameof(SurfaceCornerRadius),
            typeof(CornerRadius),
            typeof(LiquidGlassSurface),
            new PropertyMetadata(new CornerRadius(20)));

    public static readonly DependencyProperty SurfaceContentProperty =
        DependencyProperty.Register(
            nameof(SurfaceContent),
            typeof(object),
            typeof(LiquidGlassSurface),
            new PropertyMetadata(null, OnSurfaceContentChanged));

    private readonly RadialGradientBrush _specularBrush;
    private readonly LinearGradientBrush _morphSheenBrush;

    private Grid? _glassVisualLayers;
    private Border? _baseTintBorder;
    private Border? _ambientSheenBorder;
    private Border? _cursorSpecularBorder;
    private Border? _morphSheenBorder;

    private LiquidGlassEffect? _shaderEffect;
    private bool _shaderPaused = true;

    // Cached state so calls made before OnApplyTemplate() replay seamlessly once templated
    private AppSettings? _pendingSettings;
    private bool _pendingIsDarkTheme = true;
    private bool _pendingIsActiveOrAnimating;

    private bool _hasPendingOptical;
    private Point _lastNormalizedMouse = new(0.5, 0.15);
    private double _lastWidth = 280;
    private double _lastHeight = 40;
    private double _lastCornerRadius = 20;
    private double _lastSheenPhase = -0.5;
    private double _lastSheenOpacity;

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
        SnapsToDevicePixels = false;
        UseLayoutRounding = false;
        Focusable = false;

        _specularBrush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.15),
            GradientOrigin = new Point(0.5, 0.15),
            RadiusX = 0.62,
            RadiusY = 0.78,
            GradientStops = new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0x48, 0xF2, 0xF9, 0xFF), 0.0),
                new GradientStop(Color.FromArgb(0x18, 0x8A, 0xC4, 0xFF), 0.48),
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1.0)
            }
        };

        _morphSheenBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0.35),
            GradientStops = new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.0),
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.32),
                new GradientStop(Color.FromArgb(0x52, 0xE8, 0xF5, 0xFF), 0.50),
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.68),
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1.0)
            }
        };

        if (LiquidGlassEffect.IsShaderAvailable)
        {
            _shaderEffect = new LiquidGlassEffect();
        }
    }

    private static void OnSurfaceContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is LiquidGlassSurface surface && !ReferenceEquals(surface.Content, e.NewValue))
        {
            surface.Content = e.NewValue;
        }
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        if (!ReferenceEquals(SurfaceContent, newContent))
        {
            SetCurrentValue(SurfaceContentProperty, newContent);
        }
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        if (_glassVisualLayers is not null && !_shaderPaused)
        {
            _glassVisualLayers.Effect = null;
            _shaderPaused = true;
        }

        _glassVisualLayers = GetTemplateChild(PartGlassVisualLayers) as Grid;
        _baseTintBorder = GetTemplateChild(PartBaseTintBorder) as Border;
        _ambientSheenBorder = GetTemplateChild(PartAmbientSheenBorder) as Border;
        _cursorSpecularBorder = GetTemplateChild(PartCursorSpecularBorder) as Border;
        _morphSheenBorder = GetTemplateChild(PartMorphSheenBorder) as Border;

        if (_cursorSpecularBorder is not null)
            _cursorSpecularBorder.Background = _specularBrush;

        if (_morphSheenBorder is not null)
            _morphSheenBorder.Background = _morphSheenBrush;

        if (_pendingSettings is not null)
            ApplyAppearanceCore(_pendingSettings, _pendingIsDarkTheme, _pendingIsActiveOrAnimating);

        if (_hasPendingOptical)
            UpdateLiquidOpticalUniformsCore(_lastNormalizedMouse, _lastWidth, _lastHeight, _lastCornerRadius, _lastSheenPhase, _lastSheenOpacity);
    }

    public void ApplyAppearance(AppSettings settings, bool isDarkTheme, bool isActiveOrAnimating)
    {
        _pendingSettings = settings;
        _pendingIsDarkTheme = isDarkTheme;
        _pendingIsActiveOrAnimating = isActiveOrAnimating;

        if (_baseTintBorder is null)
            ApplyTemplate();

        ApplyAppearanceCore(settings, isDarkTheme, isActiveOrAnimating);
    }

    private void ApplyAppearanceCore(AppSettings settings, bool isDarkTheme, bool isActiveOrAnimating)
    {
        if (_baseTintBorder is not null)
            _baseTintBorder.Opacity = Math.Clamp(settings.GlassOpacity, 0.25, 0.98);

        if (_ambientSheenBorder is not null)
            _ambientSheenBorder.Opacity = Math.Clamp(settings.ReflectionIntensity, 0.0, 1.0);

        if (_cursorSpecularBorder is not null)
        {
            _cursorSpecularBorder.Opacity = settings.ResourceSavingMode
                ? settings.ReflectionIntensity * 0.35
                : settings.ReflectionIntensity;
        }

        bool shouldAttachShader = _shaderEffect is not null
                                  && _glassVisualLayers is not null
                                  && !settings.ResourceSavingMode
                                  && settings.AnimationQuality != AnimationQuality.Reduced
                                  && isActiveOrAnimating;

        if (shouldAttachShader && _shaderEffect is not null && _glassVisualLayers is not null)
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
                _glassVisualLayers.Effect = _shaderEffect;
                _shaderPaused = false;
            }
        }
        else if (!_shaderPaused && _glassVisualLayers is not null)
        {
            // Explicitly detach GPU pixel shader when idle/hidden/resource-saving
            _glassVisualLayers.Effect = null;
            _shaderPaused = true;
        }
    }

    public void UpdateLiquidOpticalUniforms(
        Point normalizedMouse,
        double width,
        double height,
        double cornerRadius,
        double sheenPhase,
        double sheenOpacity)
    {
        _hasPendingOptical = true;
        _lastNormalizedMouse = normalizedMouse;
        _lastWidth = width;
        _lastHeight = height;
        _lastCornerRadius = cornerRadius;
        _lastSheenPhase = sheenPhase;
        _lastSheenOpacity = sheenOpacity;

        UpdateLiquidOpticalUniformsCore(normalizedMouse, width, height, cornerRadius, sheenPhase, sheenOpacity);
    }

    private void UpdateLiquidOpticalUniformsCore(
        Point normalizedMouse,
        double width,
        double height,
        double cornerRadius,
        double sheenPhase,
        double sheenOpacity)
    {
        double nx = Math.Clamp(normalizedMouse.X, 0.0, 1.0);
        double ny = Math.Clamp(normalizedMouse.Y, 0.0, 1.0);

        _specularBrush.Center = new Point(nx, ny);
        _specularBrush.GradientOrigin = new Point(nx, ny);

        if (_morphSheenBorder is not null)
            _morphSheenBorder.Opacity = Math.Clamp(sheenOpacity, 0.0, 1.0);

        if (sheenOpacity > 0.01)
        {
            _morphSheenBrush.StartPoint = new Point(sheenPhase - 0.55, 0.0);
            _morphSheenBrush.EndPoint = new Point(sheenPhase + 0.55, 0.45);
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
