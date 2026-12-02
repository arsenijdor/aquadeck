using System.ComponentModel;
using AquaDeck.App.Localization;
using AquaDeck.Core.Devices;

namespace AquaDeck.App.ViewModels;

/// <summary>Рядок історії відправок у сайдбарі.</summary>
public sealed class HistoryItemViewModel : INotifyPropertyChanged
{
    private readonly HistoryEntry _entry;

    public HistoryItemViewModel(HistoryEntry entry)
    {
        _entry = entry;
        Loc.I.PropertyChanged += (_, _) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Title => string.IsNullOrEmpty(_entry.TitleKey)
        ? _entry.Title
        : Loc.I[_entry.TitleKey];

    public string Detail => $"{_entry.WhenUtc.ToLocalTime():HH:mm} · {_entry.Detail}";

    public bool Ok => _entry.Ok;
}
