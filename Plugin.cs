using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace VentVasco;

[BepInPlugin(Id, "VentVasco", Versao)]
public class VentVascoPlugin : BasePlugin
{
    public const string Id = "ventvasco";
    public const string Versao = "1.0.0";

    internal static ManualLogSource Logger;
    internal static ConfigEntry<bool> Ativado;
    internal static ConfigEntry<bool> ImpostorTambem;

    public override void Load()
    {
        Logger = Log;

        Ativado = Config.Bind("Geral", "Ativado", true,
            "Liga/desliga o mod. Quem entrar no duto vai de vasco.");
        ImpostorTambem = Config.Bind("Geral", "ImpostorTambem", true,
            "Se false, o impostor pode usar o duto de boa e so os outros morrem.");

        try
        {
            new Harmony(Id).PatchAll();
            Log.LogInfo("VentVasco carregado! Quem entrar no duto vai de vasco.");
        }
        catch (Exception e)
        {
            Log.LogError("Falha ao aplicar os patches: " + e);
        }
    }
}

/// <summary>
/// Roda em todo mundo quando alguem entra num duto, mas so o HOST mata
/// (evita matar duas vezes e mantem o jogo sincronizado).
/// </summary>
[HarmonyPatch(typeof(Vent), nameof(Vent.EnterVent))]
public static class EnterVentPatch
{
    public static void Postfix(PlayerControl pc)
    {
        try
        {
            if (!VentVascoPlugin.Ativado.Value) return;
            if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
            if (AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started) return;
            if (MeetingHud.Instance != null) return;

            if (pc == null || pc.Data == null) return;
            if (pc.Data.IsDead || pc.Data.Disconnected) return;

            if (!VentVascoPlugin.ImpostorTambem.Value && pc.Data.Role != null && pc.Data.Role.IsImpostor)
                return;

            Vasco.Matar(pc);
        }
        catch (Exception e)
        {
            VentVascoPlugin.Logger.LogWarning("Erro no EnterVent: " + e.Message);
        }
    }
}

internal static class Vasco
{
    /// <summary>
    /// Mata o jogador por reflexao, porque a assinatura do RpcMurderPlayer
    /// muda de versao pra versao do Among Us (bool, MurderResultFlags, etc).
    /// </summary>
    internal static void Matar(PlayerControl alvo)
    {
        var flags = BindingFlags.Public | BindingFlags.Instance;

        foreach (var m in typeof(PlayerControl).GetMethods(flags))
        {
            if (m.Name != "RpcMurderPlayer") continue;

            var ps = m.GetParameters();
            if (ps.Length != 2 || ps[0].ParameterType != typeof(PlayerControl)) continue;

            object segundo;
            if (ps[1].ParameterType == typeof(bool))
                segundo = true;
            else if (ps[1].ParameterType.IsEnum)
                segundo = Enum.Parse(ps[1].ParameterType, "Succeeded, DecisionByHost");
            else
                continue;

            m.Invoke(alvo, new object[] { alvo, segundo });
            return;
        }

        // Fallback pra versoes que so tem MurderPlayer(alvo)
        var simples = typeof(PlayerControl).GetMethod("MurderPlayer", new[] { typeof(PlayerControl) });
        if (simples != null)
        {
            simples.Invoke(alvo, new object[] { alvo });
            return;
        }

        VentVascoPlugin.Logger.LogWarning("Metodo de matar nao achado nessa versao do jogo.");
    }
}
