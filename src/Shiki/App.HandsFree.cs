using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Shiki.Core;
using Shiki.Core.Ai;
using Shiki.Core.Voice;
using Shiki.Shell;
using Shiki.UI;

namespace Shiki;

/// <summary>
/// Hands-free (Ctrl+Alt+H, or three clicks on the cat): it leaves its place, swings down at the top of the screen and keeps
/// listening, one request after another, until the shortcut again, Esc twice, its stop button or
/// "stop listening". Five quiet minutes end it too.
/// </summary>
public partial class App
{
    HandsFreeCat? _handsFree;
    DispatcherTimer? _handsFreeWatch;
    DateTime _heardAt;
    // What it has shown or opened already, so nothing shows twice.
    readonly HashSet<ChatItem> _handled = [];
    int _handsFreeHotkeyId = -1;
    // The chat was opened for a card, by itself: it closes by itself too.
    AskBubble? _openedForCard;
    DateTime _cardDoneAt;

    // Something plays through the speakers: it only listens when the talk key is pressed, so a video can't give it orders.
    PcSound? _pcSound;
    bool SomethingPlays => _handsFree != null && _pcSound?.Playing == true;

    static readonly TimeSpan QuietEnough = TimeSpan.FromMinutes(5);

    void ToggleHandsFree()
    {
        if (_handsFree != null) StopHandsFree("the shortcut");
        else StartHandsFree();
    }

    void StartHandsFree()
    {
        if (_handsFree != null) return;
        if (!_settings.AiEnabled || !ClaudeKey.Exists) { ShowDashboard(UI.Dashboard.DashPage.Ask); return; }
        if (!Microphone.Present())
        {
            ToastHost.Show(ToastWindow.Message("I can't find a microphone", "Plug one in, or check Windows' sound settings, then try hands-free again."));
            return;
        }
        Log.Info("Hands-free: on");
        AiLog.Write("hands-free", "on");
        _menu?.CloseAnimated();
        _bubble?.Close();
        if (_voicePill is { } pill) { _voicePill = null; pill.Close(); }
        _handled.Clear();
        foreach (var item in Chat.Items) _handled.Add(item);
        var cat = _handsFree = new HandsFreeCat(Skin);
        cat.StopPressed += () => StopHandsFree("Esc or its stop button");
        cat.SayPressed += () => ShowAskBubble();
        // The one cat: it leaves its place on the desktop to hang up here.
        _buddy?.Hide();
        cat.Show();
        if (_agentPill is { } working) working.Folded = true;

        var voice = Voice;
        voice.HandsFree = true;
        voice.Changed += HandsFreeShows;
        voice.HeardWords += HandsFreeHeard;
        voice.HandsFreeOver += HandsFreeSaidStop;
        Chat.Changed += HandsFreeShows;
        _heardAt = DateTime.Now;
        _pcSound = new PcSound();
        Speech.Whisper.KeepLoaded = true;
        _handsFreeWatch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _handsFreeWatch.Tick += (_, _) => KeepListening();
        _handsFreeWatch.Start();
        KeepListening();
    }

    void HandsFreeHeard() => _heardAt = DateTime.Now;
    void HandsFreeSaidStop() => StopHandsFree("said so");

    void StopHandsFree(string why)
    {
        if (_handsFree is not { } cat) return;
        Log.Info($"Hands-free: off ({why})");
        AiLog.Write("hands-free", $"off: {why}");
        _handsFree = null;
        _handsFreeWatch?.Stop();
        _handsFreeWatch = null;
        var voice = Voice;
        voice.HandsFree = false;
        voice.Changed -= HandsFreeShows;
        voice.HeardWords -= HandsFreeHeard;
        voice.HandsFreeOver -= HandsFreeSaidStop;
        Chat.Changed -= HandsFreeShows;
        voice.Cancel();
        _pcSound?.Dispose();
        _pcSound = null;
        Speech.Whisper.KeepLoaded = false;
        _mouth?.Stop();
        // Whatever it was doing stops with it, like taking your hands off the keyboard.
        _agentPill?.Stop();
        if (_openedForCard is { } opened && Chat.WaitingPlan == null && Chat.WaitingChoice == null) opened.Close();
        _openedForCard = null;
        cat.Leave(() => { if (_settings.BuddyVisible && _handsFree == null) _buddy?.Show(); });
    }

    /// <summary>Opens the microphone again whenever nothing else is going on, and ends it after a long quiet.</summary>
    void KeepListening()
    {
        if (_handsFree == null) return;
        var voice = Voice;
        // A card that was answered stays a moment, then the chat goes again.
        if (_openedForCard is { } card)
        {
            if (_bubble != card) _openedForCard = null;
            else if (Chat.WaitingPlan != null || Chat.WaitingChoice != null || Chat.Busy || Chat.Items.OfType<PlanItem>().Any(p => p.StillGoing || p.State == PlanState.Running)) _cardDoneAt = DateTime.Now;
            else if (DateTime.Now - _cardDoneAt > TimeSpan.FromSeconds(6) && !card.IsMouseOver && !card.IsActive) card.Close();
        }
        if (voice.Failures >= 2)
        {
            StopHandsFree("listening went wrong twice");
            ToastHost.Show(ToastWindow.Message("Hands-free stopped", (Chat.Items.LastOrDefault() as ChatProblem)?.Text ?? "Listening didn't work. Check the microphone and the internet, then try again."));
            return;
        }
        bool busy = Chat.Busy || voice.Using || _agentPill != null || _mouth?.Speaking == true;
        if (busy) _heardAt = DateTime.Now;
        else if (DateTime.Now - _heardAt > QuietEnough)
        {
            StopHandsFree("five quiet minutes");
            return;
        }
        bool playing = _pcSound?.Look(own: _mouth?.Speaking == true) == true;
        HandsFreeShows();
        if (playing)
        {
            // Asked for with the talk key, it still listens to the end.
            if (voice.Active && voice.FollowingUp && !voice.Held && voice.State is VoiceState.Waiting or VoiceState.Hearing) voice.Cancel();
            return;
        }
        if (voice.Active || voice.Using || Chat.Busy || _mouth?.Speaking == true || _dictation != null) return;
        bool answering = _settings.VoiceAnswers && (Chat.WaitingPlan != null || Chat.WaitingChoice != null);
        _ = voice.Listen(answering, followUp: true);
    }

    /// <summary>The sign, the cat's mood and the card, from what's really going on: "Listening" only while the microphone is open.</summary>
    void HandsFreeShows()
    {
        if (_handsFree is not { } cat) return;
        var voice = Voice;
        var (mood, words) = HandsFreeSign(voice.State, voice.Partial, voice.ReadyProgress, Chat.Busy || voice.Using, _mouth?.Speaking == true, _agentPill is { IsPaused: true }, _agentPill is { Waiting: not null },
            _agent?.Status ?? _webAgent?.Status, SomethingPlays ? $"Press {_settings.TalkHotkey} to talk" : null);
        cat.Show(mood, words, voice.Level);

        foreach (var item in Chat.Items.Where(i => !_handled.Contains(i)).ToList())
        {
            // Something to press or read properly: the chat, hanging under the cat.
            if (item is PlanItem { State: PlanState.Waiting } or ChoiceItem { Picked: null } or TableItem || item is CatSaid full && !Chat.Busy && VoicePill.Long(full.Text))
            {
                _handled.Add(item);
                cat.Hush();
                bool mine = _bubble == null;
                ShowAskBubble();
                if (mine) (_openedForCard, _cardDoneAt) = (_bubble, DateTime.Now);
            }
            else if (item is CatSaid said && !Chat.Busy)
            {
                _handled.Add(item);
                var plain = VoicePill.Plain(said.Text);
                // "Done." needs no card; an answer does.
                if (_bubble == null) { if (plain.Length <= 30 && !Informs(plain)) cat.Flash(plain); else cat.Say(plain); }
            }
            else if (item is CatDid did)
            {
                _handled.Add(item);
                // What it just did: a word on the seat, no card.
                if (_bubble == null) { if (did.Text.Length <= 44) cat.Flash(did.Text); else cat.Say(did.Text); }
            }
            else if (item is ChatProblem problem)
            {
                _handled.Add(item);
                if (_bubble == null) cat.Say(problem.Text, good: false);
            }
            else if (item is YouSaid) _handled.Add(item);
        }
    }

    /// <summary>What the sign says. Your own words come first, then what it's doing, then whether it's listening.</summary>
    internal static (HandsFreeMood Mood, string Words) HandsFreeSign(VoiceState state, string partial, double ready, bool thinking, bool talking, bool paused, bool asking, string? doing, string? press = null)
    {
        if (state is VoiceState.Waiting or VoiceState.Hearing && partial.Length > 0) return (HandsFreeMood.Hearing, partial);
        if (state == VoiceState.Understanding) return (HandsFreeMood.Thinking, "Thinking");
        if (talking) return (HandsFreeMood.Talking, "Talking");
        if (paused) return (HandsFreeMood.Paused, "Paused");
        if (asking) return (HandsFreeMood.Listening, "Your turn");
        if (state == VoiceState.Hearing) return (HandsFreeMood.Hearing, "Listening");
        if (doing is { Length: > 0 }) return (HandsFreeMood.Working, doing.TrimEnd('…', '.'));
        if (thinking) return (HandsFreeMood.Thinking, "Thinking");
        if (press != null && state == VoiceState.Off) return (HandsFreeMood.Ready, press);
        return state switch
        {
            VoiceState.Waiting => (HandsFreeMood.Listening, "Listening"),
            VoiceState.GettingReady => (HandsFreeMood.Ready, $"Getting ready, {ready * 100:0}%"),
            _ => (HandsFreeMood.Ready, "One moment"),
        };
    }
}
