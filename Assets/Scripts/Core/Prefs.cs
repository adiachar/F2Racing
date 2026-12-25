// Prefs.cs — the game's one class for saved values (structure step 5, Docs/STRUCTURE.md): a setting or any other value
// the game keeps between runs is read and written here, so one place knows how the game saves.
//  * Today every call passes straight on to Unity's PlayerPrefs: the same key, the same type, the same default. A save
//    from any older build reads exactly as before, and nothing is kept in memory here.
//  * Keys: a constant string, listed in Docs/SAVE-KEYS.md, never renamed (the build checks the list:
//    Tools/CompileCheck "keys", which follows a key through this class to the file that names it).
//  * New code calls Prefs, never PlayerPrefs: the structure lock (Tools/Guards/structure_lock.sh) fails when a file that
//    did not call PlayerPrefs starts to. The files that still do (menus, career) move over with their own work.
//  * Never in per-frame code: read a value once and keep it (a read can be a call into Android).
// No state, no static constructor: a call costs what the PlayerPrefs call cost.
using System.Runtime.CompilerServices;
using UnityEngine;

public static class Prefs
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int GetInt(string key) => PlayerPrefs.GetInt(key);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int GetInt(string key, int defaultValue) => PlayerPrefs.GetInt(key, defaultValue);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void SetInt(string key, int value) => PlayerPrefs.SetInt(key, value);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float GetFloat(string key) => PlayerPrefs.GetFloat(key);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float GetFloat(string key, float defaultValue) => PlayerPrefs.GetFloat(key, defaultValue);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void SetFloat(string key, float value) => PlayerPrefs.SetFloat(key, value);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static string GetString(string key, string defaultValue) => PlayerPrefs.GetString(key, defaultValue);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void SetString(string key, string value) => PlayerPrefs.SetString(key, value);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool HasKey(string key) => PlayerPrefs.HasKey(key);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void DeleteKey(string key) => PlayerPrefs.DeleteKey(key);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static void Save() => PlayerPrefs.Save();   // writes them to disk now (Unity also does at quit)
}
