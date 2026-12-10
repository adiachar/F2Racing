// RaceRecService.java — the foreground service Android requires while the screen may be captured (type mediaProjection,
// a quiet notification "Race recording on"). It starts the capture (RaceRec.started) and ends it when it is stopped.
package com.f2racing.rec;

import android.annotation.TargetApi;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.os.IBinder;

@TargetApi(29)
public final class RaceRecService extends Service
{
    static final String Channel = "racerec";

    @Override public IBinder onBind(Intent i) { return null; }

    @Override public int onStartCommand(Intent i, int flags, int id)
    {
        if (i == null) { stopSelf(); return START_NOT_STICKY; }
        NotificationManager nm = (NotificationManager) getSystemService(NOTIFICATION_SERVICE);
        if (nm != null) nm.createNotificationChannel(new NotificationChannel(Channel, "Race recording", NotificationManager.IMPORTANCE_LOW));
        Notification.Builder b = new Notification.Builder(this, Channel)
            .setContentTitle("Race recording on")
            .setContentText("Each race is saved to Movies / REAL GRID GP.")
            .setSmallIcon(android.R.drawable.presence_video_online)
            .setOngoing(true);
        Intent open = getPackageManager().getLaunchIntentForPackage(getPackageName());
        if (open != null) b.setContentIntent(PendingIntent.getActivity(this, 0, open, PendingIntent.FLAG_IMMUTABLE));
        try { startForeground(7101, b.build(), ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION); }
        catch (Exception e) { RaceRec.denied(); stopSelf(); return START_NOT_STICKY; }
        RaceRec.started(this, i.getIntExtra("code", 0), (Intent) i.getParcelableExtra("data"));
        return START_NOT_STICKY;
    }

    @Override public void onDestroy()
    {
        if (RaceRec.service == this) RaceRec.projectionStopped();
        super.onDestroy();
    }
}
