// Just enough of the Unity API for EngineAudio.cs and RivalAudio.cs to compile outside Unity (never built into the game).
using System;
namespace UnityEngine
{
    public class MonoBehaviour { public GameObject gameObject; }
    public class GameObject { public T AddComponent<T>() where T : new() => new T(); }
    public class Transform { public Vector3 position, right = new Vector3(1, 0, 0), forward = new Vector3(0, 0, 1); }
    public static class Time { public static float deltaTime = 0.016f; }
    public struct AudioConfiguration { public int dspBufferSize; }
    public static class AudioSettings { public static AudioConfiguration GetConfiguration() => default; public static void Reset(AudioConfiguration c) { } public static int outputSampleRate = 48000; }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero => new Vector3(0, 0, 0); public static Vector3 right => new Vector3(1, 0, 0); public static Vector3 forward => new Vector3(0, 0, 1);
        public float sqrMagnitude => x * x + y * y + z * z; public float magnitude => MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized { get { float m = magnitude; return m > 1e-9f ? this / m : zero; } }
        public void Normalize() { this = normalized; }
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator *(Vector3 a, float d) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static Vector3 operator /(Vector3 a, float d) => new Vector3(a.x / d, a.y / d, a.z / d);
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * Mathf.Clamp01(t);
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
    }
    public static class Mathf
    {
        public const float PI = MathF.PI;
        public static float Sin(float a) => MathF.Sin(a); public static float Cos(float a) => MathF.Cos(a);
        public static float Sqrt(float a) => MathF.Sqrt(a); public static float Abs(float a) => MathF.Abs(a);
        public static float Exp(float a) => MathF.Exp(a); public static float Pow(float a, float b) => MathF.Pow(a, b);
        public static float Floor(float a) => MathF.Floor(a); public static float Atan2(float a, float b) => MathF.Atan2(a, b);
        public static float Min(float a, float b) => a < b ? a : b; public static float Max(float a, float b) => a > b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b; public static int Max(int a, int b) => a > b ? a : b;
        public static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
        public static int Clamp(int v, int a, int b) => v < a ? a : v > b ? b : v;
        public static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
    }
}
public class DriverFeel { public static float FrontSlide; }
public static class Haptics { public static void Pulse(int ms, int amp) { } }
