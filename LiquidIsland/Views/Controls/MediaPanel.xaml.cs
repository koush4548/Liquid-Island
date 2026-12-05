using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LiquidIsland.Views.Controls;

/// <summary>
/// Pure presentation UserControl for the expanded Now-Playing media player panel.
/// Zero business logic: observes bound Artwork and AmbientGlowColor only to drive
/// eased ColorAnimations and artwork crossfade/morph transitions respecting AnimationIntensity &amp; ResourceSavingMode.
/// </summary>
public partial class MediaPanel : UserControl
{
    public static readonly DependencyProperty ArtworkProperty = DependencyProperty.Register(
        nameof(Artwork),
        typeof(ImageSource),
        typeof(MediaPanel),
        new PropertyMetadata(null, OnArtworkChanged));

    public static readonly DependencyProperty AmbientGlowColorProperty = DependencyProperty.Register(
        nameof(AmbientGlowColor),
        typeof(Color),
        typeof(MediaPanel),
        new PropertyMetadata(Color.FromRgb(122, 184, 255), OnAmbientGlowColorChanged));

    public static readonly DependencyProperty EnableAnimationsProperty = DependencyProperty.Register(
        nameof(EnableAnimations),
        typeof(bool),
        typeof(MediaPanel),
        new PropertyMetadata(true));

    public static readonly DependencyProperty AnimationDurationScaleProperty = DependencyProperty.Register(
        nameof(AnimationDurationScale),
        typeof(double),
        typeof(MediaPanel),
        new PropertyMetadata(1.0));

    public ImageSource? Artwork
    {
        get => (ImageSource?)GetValue(ArtworkProperty);
        set => SetValue(ArtworkProperty, value);
    }

    public Color AmbientGlowColor
    {
        get => (Color)GetValue(AmbientGlowColorProperty);
        set => SetValue(AmbientGlowColorProperty, value);
    }

    public bool EnableAnimations
    {
        get => (bool)GetValue(EnableAnimationsProperty);
        set => SetValue(EnableAnimationsProperty, value);
    }

    public double AnimationDurationScale
    {
        get => (double)GetValue(AnimationDurationScaleProperty);
        set => SetValue(AnimationDurationScaleProperty, value);
    }

    public MediaPanel()
    {
        InitializeComponent();

        SetBinding(ArtworkProperty, new Binding("ActiveSession.Artwork"));
        SetBinding(AmbientGlowColorProperty, new Binding("AmbientGlowColor"));
        SetBinding(EnableAnimationsProperty, new Binding("EnableArtworkAnimations"));
        SetBinding(AnimationDurationScaleProperty, new Binding("AnimationDurationScale"));
    }

    private static void OnArtworkChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MediaPanel panel)
            panel.TransitionArtwork(e.OldValue as ImageSource, e.NewValue as ImageSource);
    }

    private static void OnAmbientGlowColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MediaPanel panel && e.NewValue is Color nextColor)
            panel.AnimateAmbientGlow(nextColor);
    }

    private void TransitionArtwork(ImageSource? oldArtwork, ImageSource? newArtwork)
    {
        if (!EnableAnimations || oldArtwork is null || newArtwork is null || !IsVisible)
        {
            PreviousArtworkImage.BeginAnimation(OpacityProperty, null);
            PreviousArtworkImage.Source = null;
            PreviousArtworkImage.Opacity = 0;

            CurrentArtworkImage.BeginAnimation(OpacityProperty, null);
            CurrentArtworkImage.Source = newArtwork;
            CurrentArtworkImage.Opacity = 1;

            ArtworkMorphScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            ArtworkMorphScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            ArtworkMorphScale.ScaleX = 1.0;
            ArtworkMorphScale.ScaleY = 1.0;
            return;
        }

        double ms = Math.Clamp(280.0 * Math.Max(0.4, AnimationDurationScale), 120.0, 520.0);
        var duration = TimeSpan.FromMilliseconds(ms);
        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };

        PreviousArtworkImage.Source = oldArtwork;
        PreviousArtworkImage.Opacity = 1.0;

        CurrentArtworkImage.Source = newArtwork;
        CurrentArtworkImage.Opacity = 0.0;

        var fadeIn = new DoubleAnimation(0.0, 1.0, duration) { EasingFunction = easeOut };
        var fadeOut = new DoubleAnimation(1.0, 0.0, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        fadeOut.Completed += (_, _) => PreviousArtworkImage.Source = null;

        var scaleX = new DoubleAnimation(0.955, 1.0, duration) { EasingFunction = easeOut };
        var scaleY = new DoubleAnimation(0.955, 1.0, duration) { EasingFunction = easeOut };

        CurrentArtworkImage.BeginAnimation(OpacityProperty, fadeIn);
        PreviousArtworkImage.BeginAnimation(OpacityProperty, fadeOut);
        ArtworkMorphScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
        ArtworkMorphScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);
    }

    private void AnimateAmbientGlow(Color targetColor)
    {
        Color innerTarget = Color.FromArgb(0x52, targetColor.R, targetColor.G, targetColor.B);
        Color midTarget = Color.FromArgb(0x20, targetColor.R, targetColor.G, targetColor.B);

        if (!EnableAnimations || !IsVisible)
        {
            AmbientGlowInnerStop.BeginAnimation(GradientStop.ColorProperty, null);
            AmbientGlowMidStop.BeginAnimation(GradientStop.ColorProperty, null);
            AmbientGlowInnerStop.Color = innerTarget;
            AmbientGlowMidStop.Color = midTarget;
            return;
        }

        double ms = Math.Clamp(520.0 * Math.Max(0.4, AnimationDurationScale), 200.0, 900.0);
        var duration = TimeSpan.FromMilliseconds(ms);
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };

        AmbientGlowInnerStop.BeginAnimation(
            GradientStop.ColorProperty,
            new ColorAnimation(innerTarget, duration) { EasingFunction = ease });

        AmbientGlowMidStop.BeginAnimation(
            GradientStop.ColorProperty,
            new ColorAnimation(midTarget, duration) { EasingFunction = ease });
    }
}
