package com.adiachar.f2google;

// implemented in C# (MpGoogle.Reply, an AndroidJavaProxy); token is null on failure
public interface F2GoogleCallback
{
    void onResult(String token, String error);
}
