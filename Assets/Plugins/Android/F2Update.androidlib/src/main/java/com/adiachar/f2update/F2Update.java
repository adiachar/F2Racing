package com.adiachar.f2update;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.util.Log;
import java.io.File;

// Opens Android's installer for the APK the game downloaded (UI/MenuUpdate.cs). Android asks the player once to allow
// installs from this game, then installs over it (same package, same signing key): the saves stay.
public final class F2Update {
    public static boolean install(Activity a, String path) {
        try {
            File f = new File(path);
            if (!f.exists()) return false;
            Uri uri = F2UpdateProvider.getUriForFile(a, a.getPackageName() + ".f2update", f);
            Intent i = new Intent(Intent.ACTION_VIEW);
            i.setDataAndType(uri, "application/vnd.android.package-archive");
            i.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_ACTIVITY_NEW_TASK);
            a.startActivity(i);
            return true;
        } catch (Exception e) {
            Log.w("F2Update", "install failed", e);
            return false;
        }
    }
}
