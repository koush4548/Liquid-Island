using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LiquidIsland.Views.Controls;

/// <summary>
/// Pure presentation UserControl for the compact island media thumbnail + equalizer/pause indicator.
/// Zero business logic: observes bound artwork/playback properties only to drive smooth crossfades
/// and pause/resume the equalizer storyboard (zero CPU when idle or in resource-saving mode).
/// </summary>
public partial class CompactMediaIndicator : UserControl
{
    public static readonly DependencyProperty ArtworkProperty = DependencyProperty.Register(
        nameof(Artwork),
        typeof(ImageSource),
        typeof(CompactMediaIndicator),
        new PropertyMetadata(null, OnArtworkChanged));

    public static readonly DependencyProperty IsEqualizerActiveProperty = DependencyProperty.Register(
        nameof(IsEqualizerActive),
        typeof(bool),
        typeof(CompactMediaIndicator),
        new PropertyMetadata(false, OnEqualizerStateChanged));

    public static readonly DependencyProperty EnableAnimationsProperty = DependencyProperty.Register(
        nameof(EnableAnimations),
        typeof(bool),
        typeof(CompactMediaIndicator),
        new PropertyMetadata(true, OnEqualizerStateChanged));

    public ImageSource? Artwork
    {
        get => (ImageSource?)GetValue(ArtworkProperty);
        set => SetValue(ArtworkProperty, value);
    }

    public bool IsEqualizerActive
    {
        get => (bool)GetValue(IsEqualizerActiveProperty);
        set => SetValue(IsEqualizerActiveProperty, value);
    }

    public bool EnableAnimations
    {
        get => (bool)GetValue(EnableAnimationsProperty);
        set => SetValue(EnableAnimationsProperty, value);
    }

    private bool _equalizerRunning;

    public CompactMediaIndicator()
    {
        InitializeComponent();

        SetBinding(ArtworkProperty, new Binding("ActiveSession.Artwork"));
        SetBinding(IsEqualizerActiveProperty, new Binding("IsPlaying"));
        SetBinding(EnableAnimationsProperty, new Binding("EnableArtworkAnimations"));

        Loaded += (_, _) => UpdateEqualizerAnimation();
        Unloaded += (_, _) => StopEqualizerAnimation();
        IsVisibleChanged += (_, _) => UpdateEqualizerAnimation();
    }

    private static void OnArtworkChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CompactMediaIndicator indicator)
            indicator.TransitionArtwork(e.OldValue as ImageSource, e.NewValue as ImageSource);
    }

    private static void OnEqualizerStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CompactMediaIndicator indicator)
            indicator.UpdateEqualizerAnimation();
    }

    private void TransitionArtwork(ImageSource? oldArtwork, ImageSource? newArtwork)
    {
        if (!EnableAnimations || oldArtwork is null || newArtwork is null || !IsVisible)
        {
            PreviousThumbImage.Source = null;
            PreviousThumbImage.Opacity = 0;
            CurrentThumbImage.BeginAnimation(OpacityProperty, null);
            CurrentThumbImage.Source = newArtwork;
            CurrentThumbImage.Opacity = 1;
            return;
        }

        PreviousThumbImage.Source = oldArtwork;
        PreviousThumbImage.Opacity = 1;
        CurrentThumbImage.Source = newArtwork;
        CurrentThumbImage.Opacity = 0;

        var duration = TimeSpan.FromMilliseconds(220);
        var fadeIn = new DoubleAnimation(0, 1, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var fadeOut = new DoubleAnimation(1, 0, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        fadeOut.Completed += (_, _) => PreviousThumbImage.Source = null;

        CurrentThumbImage.BeginAnimation(OpacityProperty, fadeIn);
        PreviousThumbImage.BeginAnimation(OpacityProperty, fadeOut);
    }

    private void UpdateEqualizerAnimation()
    {
        bool shouldAnimate = IsLoaded && IsVisible && IsEqualizerActive && EnableAnimations;
        if (shouldAnimate && !_equalizerRunning)
        {
            if (Resources["EqualizerStoryboard"] is Storyboard sb)
            {
                sb.Begin(this, isControllable: true);
                _equalizerRunning = true;
            }
        }
        else if (!shouldAnimate && _equalizerRunning)
        {
            StopEqualizerAnimation();
        }
    }

    private void StopEqualizerAnimation()
    {
        if (!_equalizerRunning) return;
        if (Resources["EqualizerStoryboard"] is Storyboard sb)
            sb.Stop(this);
        _equalizerRunning = false;
    }
}
