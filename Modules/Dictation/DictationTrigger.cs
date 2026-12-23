using System;

namespace AgyPet.Modules.Dictation;

public enum TriggerAction
{
    None,
    OpenMic,   // the key went down: start hearing at once, show nothing yet
    Begin,     // it's a real dictation: show the card
    HandsFree, // the key can be let go
    Finish,
    Discard,   // a stray tap: drop the sound and say nothing
    Cancel
}

// Turns presses of the shortcut into dictation: hold to talk, double-tap for hands-free. No Windows calls and no timers:
// the owner passes the time of each press and calls Tick at Deadline.
public sealed class DictationTrigger
{
    public static readonly TimeSpan HoldAfter = TimeSpan.FromMilliseconds(200);
    public static readonly TimeSpan DoubleTapWithin = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan SecondTapHold = TimeSpan.FromMilliseconds(300);
    public static readonly TimeSpan QuickCancel = TimeSpan.FromMilliseconds(500);

    private enum State { Idle, FirstDown, BetweenTaps, SecondDown, Holding, HandsFree }

    private readonly Action<TriggerAction> _act;
    private State _state;
    private TimeSpan _since;

    public DictationTrigger(Action<TriggerAction> act) { _act = act; }

    public bool DoubleTap { get; set; } = true;
    public bool IsActive => _state != State.Idle;
    public bool IsHandsFree => _state == State.HandsFree;

    public TimeSpan? Deadline => _state switch
    {
        State.FirstDown => _since + HoldAfter,
        State.BetweenTaps => _since + DoubleTapWithin,
        _ => null
    };

    public void Press(TimeSpan now)
    {
        Tick(now);
        switch (_state)
        {
            case State.Idle: Go(State.FirstDown, now, TriggerAction.OpenMic); break;
            case State.BetweenTaps: Go(State.SecondDown, now, TriggerAction.Begin); break;
            case State.HandsFree: StopHandsFree(now); break;
        }
    }

    public void Release(TimeSpan now)
    {
        Tick(now);
        switch (_state)
        {
            case State.FirstDown when DoubleTap: _state = State.BetweenTaps; break; // timed from the first press
            case State.FirstDown: Go(State.Idle, now, TriggerAction.Discard); break;
            case State.SecondDown when now - _since < SecondTapHold: Go(State.HandsFree, now, TriggerAction.HandsFree); break;
            case State.SecondDown or State.Holding: Go(State.Idle, now, TriggerAction.Finish); break;
        }
    }

    public void Tick(TimeSpan now)
    {
        if (Deadline is not { } at || now < at) return;
        if (_state == State.FirstDown) Go(State.Holding, _since, TriggerAction.Begin);
        else Go(State.Idle, now, TriggerAction.Discard);
    }

    // The hands-free shortcut, the mini, Talk and Retry: one press starts, one press stops.
    public void ToggleHandsFree(TimeSpan now)
    {
        if (_state == State.HandsFree) { StopHandsFree(now); return; }
        if (_state != State.Idle) { Go(State.HandsFree, now, _state is State.FirstDown or State.BetweenTaps ? TriggerAction.Begin : TriggerAction.None); return; }
        _act(TriggerAction.OpenMic);
        Go(State.HandsFree, now, TriggerAction.Begin);
    }

    // A click on the card. Unlike a key press, it never counts as a quick cancel.
    public void Finish(TimeSpan now) { if (_state is State.HandsFree or State.Holding or State.SecondDown) Go(State.Idle, now, TriggerAction.Finish); }

    // Esc, a locked screen, or another key pressed with the shortcut.
    public void Cancel()
    {
        if (_state == State.Idle) return;
        Go(State.Idle, _since, _state is State.FirstDown or State.BetweenTaps ? TriggerAction.Discard : TriggerAction.Cancel);
    }

    // The session ended for its own reasons, such as a missing microphone.
    public void Reset() => _state = State.Idle;

    private void StopHandsFree(TimeSpan now) => Go(State.Idle, now, now - _since < QuickCancel ? TriggerAction.Cancel : TriggerAction.Finish);

    private void Go(State state, TimeSpan since, TriggerAction action)
    {
        _state = state;
        _since = since;
        if (action != TriggerAction.None) _act(action);
    }
}
