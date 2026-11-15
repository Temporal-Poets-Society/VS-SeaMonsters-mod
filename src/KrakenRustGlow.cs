using System;
using System.Collections.Generic;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common.Entities;

namespace SeaMonsters;

/// <summary>Only marked Kraken skin faces receive a masked, client-side breathing glow.</summary>
public static class KrakenRustGlow
{
    public const int SkinMarker = 1;
    public const double PeriodSeconds = 8;
    public const float Minimum = .12f, Maximum = .55f;
    public const string Marker = "// seamonsters-rust-pulse-v1";
    const string Uniform = "seamonstersRustPulse";
    const string HarmonyId = "seamonsters.rustglow";
    static readonly HashSet<IShaderProgram> injected = new();
    static readonly Dictionary<IShaderProgram,string> originals = new();
    static Harmony harmony;
    static ICoreClientAPI client;
    static bool disabled;

    public static float Strength(double seconds, long entityId, bool alive = true)
    {
        if (!alive) return 0;
        double phase = (entityId % 997 + 997) % 997 / 997.0;
        double breath = .5 - .5 * Math.Cos(Math.Tau * (seconds / PeriodSeconds + phase));
        return Minimum + (Maximum - Minimum) * (float)breath;
    }

    public static string Inject(string source)
    {
        if (source == null || source.Contains(Marker)) return source;
        if (!source.Contains("void main()") || !source.Contains("texColor *= color;")
            || !source.Contains("glowLevel + glow") || !source.Contains("glowLevel+glow")) return null;
        const string lighting = """
            float seamonstersEmission = 0.0;
            if (seamonstersRustPulse > 0.0 && (renderFlags & 255) == 1) {
                // Select orange corrosion from the original diffuse, before scene lighting/fog.
                float rustMask = smoothstep(0.035, 0.14, texColor.r - texColor.g)
                    * smoothstep(0.025, 0.12, texColor.g - texColor.b)
                    * smoothstep(0.18, 0.40, texColor.r);
                seamonstersEmission = rustMask * seamonstersRustPulse;
            }
            texColor *= vec4(max(color.rgb, vec3(seamonstersEmission)), color.a);
            """;
        return source.Replace("void main()", Marker + "\nuniform float " + Uniform + ";\nvoid main()")
            .Replace("texColor *= color;", lighting)
            .Replace("glowLevel + glow", "glowLevel + glow + seamonstersEmission")
            .Replace("glowLevel+glow", "glowLevel+glow+seamonstersEmission")
            .Replace("fogAmount + glowLevel", "fogAmount + glowLevel + seamonstersEmission");
    }

    public static void Start(ICoreClientAPI api)
    {
        client = api;
        disabled = false;
        harmony = new Harmony(HarmonyId);
        try
        {
            var registry = AccessTools.TypeByName("Vintagestory.Client.NoObf.ShaderRegistry");
            var program = AccessTools.TypeByName("Vintagestory.Client.NoObf.ShaderProgram");
            var renderer = AccessTools.TypeByName("Vintagestory.GameContent.EntityShapeRenderer");
            harmony.Patch(AccessTools.Method(registry,"LoadShaderProgram"),
                postfix: new HarmonyMethod(typeof(KrakenRustGlow),nameof(Loaded)));
            harmony.Patch(AccessTools.Method(program,"Compile"),
                postfix: new HarmonyMethod(typeof(KrakenRustGlow),nameof(Compiled)));
            harmony.Patch(AccessTools.Method(renderer,"DoRender3DOpaqueBatched"),
                prefix: new HarmonyMethod(typeof(KrakenRustGlow),nameof(BeforeDraw)),
                finalizer: new HarmonyMethod(typeof(KrakenRustGlow),nameof(AfterDraw)));
            api.Event.LevelFinalize += FinalizeLevel;
        }
        catch (Exception e)
        {
            harmony.UnpatchAll(HarmonyId);
            api.Logger.Warning("[seamonsters] Rust pulse unavailable; keeping ordinary textures and steady eyes: {0}",e.Message);
        }
    }

    static void FinalizeLevel()
    {
        if (!disabled && injected.Count == 0) client.Shader.ReloadShaders();
    }

    static void Loaded(object program)
    {
        if (disabled || program is not IShaderProgram shader || shader.PassName != "entityanimated") return;
        string source = shader.FragmentShader?.Code;
        string changed = Inject(source);
        if (changed == null)
        {
            client.Logger.Warning("[seamonsters] Entity shader changed; rust pulse disabled, steady eyes retained.");
            return;
        }
        if (source.Contains(Marker)) { injected.Add(shader); return; }
        originals[shader] = source;
        shader.FragmentShader.Code = changed;
        injected.Add(shader);
    }

    static void Compiled(object __instance, ref bool __result)
    {
        if (__result || __instance is not IShaderProgram shader || !originals.Remove(shader,out string source)) return;
        // A driver rejecting the extension gets the original entity shader immediately.
        disabled = true;
        injected.Remove(shader);
        shader.FragmentShader.Code = source;
        __result = shader.Compile();
        client.Logger.Warning("[seamonsters] Rust pulse shader rejected; restored original entity shader (success: {0}).",__result);
    }

    static void BeforeDraw(Entity ___entity, ICoreClientAPI ___capi, bool isShadowPass, out IShaderProgram __state)
    {
        __state = null;
        if (isShadowPass || ___entity is not EntityKraken kraken) return;
        var shader = ___capi.Render.CurrentActiveShader;
        if (shader == null || !injected.Contains(shader)) return;
        float pulse = Strength(___capi.World.ElapsedMilliseconds / 1000.0, kraken.EntityId, kraken.Alive);
        shader.Uniform(Uniform,pulse);
        __state = shader;
    }

    static Exception AfterDraw(Exception __exception, IShaderProgram __state)
    {
        // The batched shader is shared with other creatures; never leak the Kraken's pulse.
        if (__state != null && !__state.Disposed) __state.Uniform(Uniform,0f);
        return __exception;
    }

    public static void Dispose()
    {
        if (client != null) client.Event.LevelFinalize -= FinalizeLevel;
        harmony?.UnpatchAll(HarmonyId);
        harmony = null;
        client = null;
        injected.Clear();
        originals.Clear();
    }
}
