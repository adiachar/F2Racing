package com.adiachar.f2google;

import android.app.Activity;
import android.os.CancellationSignal;
import androidx.credentials.Credential;
import androidx.credentials.CredentialManager;
import androidx.credentials.CredentialManagerCallback;
import androidx.credentials.CustomCredential;
import androidx.credentials.GetCredentialRequest;
import androidx.credentials.GetCredentialResponse;
import androidx.credentials.exceptions.GetCredentialCancellationException;
import androidx.credentials.exceptions.GetCredentialException;
import androidx.credentials.exceptions.NoCredentialException;
import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption;
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential;

// "Continue with Google": Google's own account sheet (Credential Manager) gives a Google ID token for the game's
// server (its audience is the web client ID). error: "cancel", "none" (no Google account / Play services), or
// "fail:<type>".
public final class F2Google
{
    public static void signIn(final Activity act, final String webClientId, final F2GoogleCallback cb)
    {
        act.runOnUiThread(new Runnable() { public void run() { start(act, webClientId, cb); } });
    }

    static void start(Activity act, String webClientId, final F2GoogleCallback cb)
    {
        try
        {
            GetSignInWithGoogleOption opt = new GetSignInWithGoogleOption.Builder(webClientId).build();
            GetCredentialRequest req = new GetCredentialRequest.Builder().addCredentialOption(opt).build();
            CredentialManager.create(act).getCredentialAsync(act, req, new CancellationSignal(), Runnable::run,
                new CredentialManagerCallback<GetCredentialResponse, GetCredentialException>()
                {
                    @Override public void onResult(GetCredentialResponse r)
                    {
                        Credential c = r.getCredential();
                        if (c instanceof CustomCredential && GoogleIdTokenCredential.TYPE_GOOGLE_ID_TOKEN_CREDENTIAL.equals(c.getType()))
                        {
                            try { cb.onResult(GoogleIdTokenCredential.createFrom(c.getData()).getIdToken(), null); }
                            catch (Exception e) { cb.onResult(null, "fail:token"); }
                        }
                        else cb.onResult(null, "fail:type");
                    }

                    @Override public void onError(GetCredentialException e)
                    {
                        if (e instanceof GetCredentialCancellationException) cb.onResult(null, "cancel");
                        else if (e instanceof NoCredentialException) cb.onResult(null, "none");
                        else cb.onResult(null, "fail:" + e.getType());
                    }
                });
        }
        catch (Throwable t) { cb.onResult(null, "fail:" + t.getClass().getSimpleName()); }
    }
}
