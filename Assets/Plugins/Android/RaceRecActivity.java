// RaceRecActivity.java — an invisible page that shows Android's "start recording?" dialog and hands the answer to
// RaceRec (the game's own activity is left as it is). RaceRec.java has the whole recorder.
package com.f2racing.rec;

import android.annotation.TargetApi;
import android.app.Activity;
import android.content.Intent;
import android.media.projection.MediaProjectionManager;
import android.os.Bundle;

@TargetApi(29)
public final class RaceRecActivity extends Activity
{
    boolean asked;

    @Override protected void onCreate(Bundle saved)
    {
        super.onCreate(saved);
        if (saved != null) { asked = true; return; }   // brought back after the system closed it: the answer still comes
        try
        {
            MediaProjectionManager m = (MediaProjectionManager) getSystemService(MEDIA_PROJECTION_SERVICE);
            startActivityForResult(m.createScreenCaptureIntent(), 7102);
            asked = true;
        }
        catch (Exception e) { RaceRec.denied(); finish(); }
    }

    @Override protected void onSaveInstanceState(Bundle out) { super.onSaveInstanceState(out); out.putBoolean("asked", true); }

    @Override protected void onActivityResult(int request, int code, Intent data)
    {
        super.onActivityResult(request, code, data);
        if (request == 7102) RaceRec.consent(getApplicationContext(), code, data);
        finish();
        overridePendingTransition(0, 0);
    }
}
