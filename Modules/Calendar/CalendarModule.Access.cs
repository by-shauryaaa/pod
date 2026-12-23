using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Security;

namespace AgyPet.Modules.Calendar;

public sealed partial class CalendarModule
{
    public Geometry LauncherIcon => MaterialSymbols.EventNote;
    public Color LauncherColor => CardSurface;
    // Its manual view covers every state, including not being set up.
    public CardPresentation? DrawerCard => new CardPresentation(CardVisibility.Normal, CardSurface, "drawer");

    private sealed class AccessView : Grid
    {
        public CalendarCardView EventView { get; } = new();
        public ModuleAccessView StatusView { get; } = new();
        public AccessView()
        {
            Children.Add(EventView);
            Children.Add(StatusView);
        }
    }

    public FrameworkElement CreateDrawerCard()
    {
        var view = new AccessView();
        view.EventView.JoinRequested += (_, key) => Join(key);
        view.EventView.MoreRequested += (_, key) => More(key);
        return view;
    }

    // Builds a manual view without evaluating the notification phase engine or changing
    // hover, pinning, reminder, birthday or lifecycle state.
    public CalendarCardViewModel? BuildAccessModel(bool expanded)
    {
        var now = Services.Now();
        var result = _result;
        if (result?.Primary == null)
        {
            var next = CurrentEvents().Where(e => e.EndUtc > now && (!Settings.HideDeclined || e.Self != SelfResponse.Declined))
                .OrderBy(e => e.StartUtc).ThenBy(CalendarOrder).FirstOrDefault();
            if (next == null) return null;
            var phase = next.IsBirthday ? CalendarPhase.Birthday : next.IsAllDay ? CalendarPhase.AllDay
                : next.StartUtc > now ? CalendarPhase.Upcoming : CalendarPhase.InProgress;
            result = new PhaseResult(new PhaseItem(next, phase), Array.Empty<PhaseItem>(),
                CalendarCardForm.Normal, DateTimeOffset.MaxValue, false, Array.Empty<CalendarEvent>());
        }
        return CalendarPresenter.Build(new PresenterInput(result, now, Services.Zone(), Services.Culture(),
            expanded ? CardLayout.Expanded : CardLayout.Normal, Privacy, CalendarOf, _statusText));
    }

    public string AccessStatus
    {
        get
        {
            try
            {
                return IsSyncing ? "Syncing…" : !HasClient ? "Set up Calendar"
                    : Settings.Accounts.Count == 0 ? "Connect your calendar"
                    : Settings.Accounts.Any(a => a.Status != CalendarAccountStatus.Connected) ? "Reconnect your calendar"
                    : LastProblem != SyncProblem.None ? "Calendar sync unavailable" : "No upcoming events";
            }
            catch (SecretStoreException) { return "Calendar setup unavailable"; }
        }
    }

    public void ApplyDrawerCard(FrameworkElement view, bool expanded)
    {
        if (view is not AccessView access) return;
        var model = BuildAccessModel(expanded);
        // Clear old targets even when the event view is being hidden.
        access.EventView.Apply(model);
        access.EventView.Visibility = model != null ? Visibility.Visible : Visibility.Collapsed;
        access.StatusView.Visibility = model == null ? Visibility.Visible : Visibility.Collapsed;
        if (model == null)
            access.StatusView.Apply(LauncherIcon, Name, AccessStatus,
                "Manage connected calendars in Settings, or refresh to check for events.", expanded,
                ("Refresh", () => { _ = SyncNowAsync(); }),
                ("Settings", () => MainWindow.Instance?.OpenSettingsWindow("calendar")));
    }
}
