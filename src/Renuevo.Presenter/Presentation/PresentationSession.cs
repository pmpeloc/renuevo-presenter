using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Renuevo.Presenter.Presentation;

public sealed class PresentationSession : INotifyPropertyChanged
{
    private int _slideIndex = -1;

    public PresentationItemSnapshot? ActiveItem { get; private set; }
    public bool IsPublicBlackout { get; private set; }
    public bool IsPublicTextCleared { get; private set; }
    public bool IsPublicBackgroundCleared { get; private set; }
    public int CurrentIndex => _slideIndex;
    public SlideSnapshot? Current => SlideAt(_slideIndex);
    public SlideSnapshot? Next => SlideAt(_slideIndex + 1);

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Load(PresentationItemSnapshot item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ActiveItem = item;
        _slideIndex = item.Slides.Count == 0 ? -1 : 0;
        NotifyAll();
    }

    public bool MoveNext()
    {
        if (ActiveItem is null || _slideIndex + 1 >= ActiveItem.Slides.Count)
        {
            return false;
        }

        _slideIndex++;
        NotifySlides();
        return true;
    }

    public bool MovePrevious()
    {
        if (_slideIndex <= 0)
        {
            return false;
        }

        _slideIndex--;
        NotifySlides();
        return true;
    }

    public bool MoveTo(int index)
    {
        if (ActiveItem is null || index < 0 || index >= ActiveItem.Slides.Count)
        {
            return false;
        }

        _slideIndex = index;
        NotifySlides();
        return true;
    }

    public void SetPublicBlackout(bool enabled)
    {
        if (IsPublicBlackout == enabled)
        {
            return;
        }

        IsPublicBlackout = enabled;
        OnPropertyChanged(nameof(IsPublicBlackout));
    }

    public void SetPublicTextCleared(bool enabled)
    {
        if (IsPublicTextCleared == enabled)
        {
            return;
        }

        IsPublicTextCleared = enabled;
        OnPropertyChanged(nameof(IsPublicTextCleared));
    }

    public void SetPublicBackgroundCleared(bool enabled)
    {
        if (IsPublicBackgroundCleared == enabled)
        {
            return;
        }

        IsPublicBackgroundCleared = enabled;
        OnPropertyChanged(nameof(IsPublicBackgroundCleared));
    }

    private SlideSnapshot? SlideAt(int index) =>
        ActiveItem is not null && index >= 0 && index < ActiveItem.Slides.Count
            ? ActiveItem.Slides[index]
            : null;

    private void NotifyAll()
    {
        OnPropertyChanged(nameof(ActiveItem));
        NotifySlides();
    }

    private void NotifySlides()
    {
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(Next));
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
