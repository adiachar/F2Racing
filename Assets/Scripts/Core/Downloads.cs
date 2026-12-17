// Downloads.cs — everything the game saves or fetches in the background, in one list (Adi, Dec 17: "it should download
// in background and pause when I play another race (for better performance pause downloads). Also we need to have a
// section in menu for downloads and its status. It will help us in future for downloading bundles, outfits etc from
// servers"). The Downloads page (UI/MenuDownloads.cs) shows this list; each kind of download is a subclass of Item:
// today the replay saved as a video (GameManagerReplay.cs, VideoJob); later a server's bundles or outfits.
//  * One item works at a time, the oldest first; the rest wait (Queued). An item works only when it says it can (Ready):
//    a race (or anything as heavy) never runs beside a download: the item is held (Paused, with why) and carries on
//    by itself when it can again. The player can pause, resume or cancel any item.
//  * Each frame (GameManager.Update): one test while nothing is waiting; the working item's Step otherwise. Nothing
//    allocated per frame: an item builds its status text only when it changes.
//  * The list lives while the game runs (a download made for the running game's memory, such as a race's recording,
//    can not outlive it); finished items stay listed until the player clears them.
using System.Collections.Generic;
using UnityEngine;

public static class Downloads
{
    public enum State { Queued, Running, Paused, Done, Failed, Cancelled }

    public abstract class Item
    {
        public string title = "", detail = "";   // "MONZA RACE", "TV cameras  ·  HUD on  ·  12:40"
        public string kind = "";                  // "VIDEO" today; "BUNDLE", "OUTFIT" later
        public State state = State.Queued;
        public float progress;                    // 0..1
        public string note = "";                  // the status line: time left, why it waits, what went wrong, where it went
        public bool held;                         // paused by the player (it waits for Resume)
        public bool seen;                         // a finished item the Downloads page has shown
        public int id;
        // can it work this frame? why: the note while it can not ("Paused while you race")
        public abstract bool Ready(out string why);
        public abstract void Begin();     // starts, or carries on after a pause
        public abstract void Step();      // this frame's work; it sets state to Done or Failed when it ends
        public abstract void Hold();      // stops for now, keeps what is done (the next Begin carries on)
        public abstract void Abort();     // cancelled: what it made is removed, its memory freed
        public virtual bool CanHold => true;
        public virtual bool CanCancel => true;
        // it waits for the player's tap on Resume (a race's video after another race: Resume loads its circuit again)
        public virtual bool WantsTap => false;
        public virtual void Resumed() { }  // Resume tapped (after held is cleared)
        public bool Started;                      // begun once (a later one of its kind waits for it)
        public bool Finished => state == State.Done || state == State.Failed || state == State.Cancelled;
    }

    public static readonly List<Item> All = new List<Item>();
    static Item working;
    static int nextId = 1;
    public static int Version { get; private set; }   // changes when the list or an item's state changes (the page rebuilds its text then)

    public static Item Working => working;
    // something waiting or working (the menu's Downloads button shows it)
    public static int Pending { get { int n = 0; foreach (var it in All) if (!it.Finished) n++; return n; } }
    public static int Unseen { get { int n = 0; foreach (var it in All) if (it.Finished && !it.seen) n++; return n; } }
    public static bool Busy => working != null && working.state == State.Running;

    public static void Add(Item it)
    {
        if (it == null) return;
        it.id = nextId++; it.state = State.Queued; All.Add(it); Version++;
    }

    // once a frame (GameManager.Update)
    public static void Tick()
    {
        if (working != null)
        {
            if (working.state != State.Running) { working = null; Version++; }
            else
            {
                string why = null;
                if (working.held || !working.Ready(out why))
                {
                    working.Hold(); working.state = State.Paused;
                    if (!working.held) working.note = why ?? "Paused";
                    working = null; Version++;
                    return;
                }
                working.Step();
                if (working.state != State.Running) { working = null; Version++; }
                return;
            }
        }
        // the oldest that waits and can work now. A started one that is paused keeps its place: the later ones of its
        // kind wait for it (a video's file is open: the next video can only start once it is finished)
        string blocked = null;
        for (int i = 0; i < All.Count; i++)
        {
            var it = All[i];
            if (it.Finished || (blocked != null && it.kind == blocked)) continue;
            if (it.held) { if (it.Started) blocked = it.kind; continue; }
            if (!it.Ready(out string why))
            {
                if (it.note != why) { it.note = why; Version++; }
                if (it.Started) blocked = it.kind;
                continue;
            }
            it.state = State.Running; it.Started = true; it.Begin();
            if (it.state == State.Running) working = it;
            Version++;
            break;
        }
    }

    public static void Pause(Item it)
    {
        if (it == null || it.Finished || !it.CanHold) return;
        it.held = true; it.note = "Paused";
        if (it == working) { it.Hold(); it.state = State.Paused; working = null; }
        else if (it.state == State.Queued) it.state = State.Paused;
        Version++;
    }
    public static void Resume(Item it)
    {
        if (it == null || it.Finished) return;
        it.held = false; it.note = "Waiting";
        it.Resumed();
        Version++;
    }
    // the working item stopped now, before something heavy starts on this frame (a race loading), with why as its note
    public static void HoldWorking(string why)
    {
        if (working == null) return;
        if (working.state == State.Running) { working.Hold(); working.state = State.Paused; if (!working.held) working.note = why; }
        working = null; Version++;
    }
    // a finished one off the list
    public static void Remove(Item it)
    {
        if (it == null || !it.Finished) return;
        All.Remove(it); Version++;
    }
    public static void Cancel(Item it)
    {
        if (it == null || it.Finished || !it.CanCancel) return;
        if (it == working) { it.Hold(); working = null; }
        it.Abort(); it.state = State.Cancelled; it.note = "Cancelled"; it.seen = true;
        Version++;
    }
    // the finished ones off the list
    public static void ClearFinished()
    {
        for (int i = All.Count - 1; i >= 0; i--) if (All[i].Finished) All.RemoveAt(i);
        Version++;
    }
    public static void Changed() => Version++;
}
