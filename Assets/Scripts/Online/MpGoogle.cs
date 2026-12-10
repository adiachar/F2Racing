// MpGoogle.cs — Google sign-in on the phone, for MpAccount (a Google ID token for the server). Needs the game's Google
// Cloud sign-in IDs (Docs/MULTIPLAYER.md, "Server and Google setup"); until they are in, it answers with a line to
// show and the guest sign-in is the way in. The Android side (Credential Manager) comes with that setup.
using System;

public static class MpGoogle
{
    public static bool Available { get { return false; } }

    // done(idToken, null) or done(null, a line to show the player)
    public static void SignIn(Action<string, string> done)
    {
        done(null, "Google sign-in opens soon. Play as guest for now: you can add Google later.");
    }
}
