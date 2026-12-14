using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace VentVasco;

[BepInPlugin(Id, "VentVasco", Versao)]
public class VentVascoPlugin : BasePlugin
{
    public const string Id = "ventvasco";
    public const string Versao = "1.1.0";

    internal static ManualLogSource Logger;
    internal static ConfigEntry<bool> Ativado;
    internal static ConfigEntry<bool> ImpostorTambem;
    internal static ConfigEntry<float> Atraso;
    internal static ConfigEntry<bool> MostrarSeta;
    internal static ConfigEntry<bool> SetaDaPropriaMorte;
    internal static ConfigEntry<float> DuracaoSeta;

    public override void Load()
    {
        Logger = Log;

        Ativado = Config.Bind("Geral", "Ativado", true,
            "Liga/desliga o mod. Quem entrar no duto vai de vasco.");
        ImpostorTambem = Config.Bind("Geral", "ImpostorTambem", true,
            "Se false, o impostor pode usar o duto de boa e so os outros morrem.");
        Atraso = Config.Bind("Geral", "AtrasoSegundos", 1.0f,
            "Quantos segundos depois de entrar no duto a pessoa morre (so o host usa).");

        MostrarSeta = Config.Bind("Seta", "MostrarSeta", true,
            "Mostra seta apontando pra onde alguem morreu no duto. So aparece pra quem morreu por duto.");
        SetaDaPropriaMorte = Config.Bind("Seta", "SetaDaPropriaMorte", false,
            "Se true, tambem mostra seta pro lugar da SUA morte.");
        DuracaoSeta = Config.Bind("Seta", "DuracaoSeta", 30.0f,
            "Segundos que a seta fica na tela. 0 = ate acabar a partida.");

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
/// Roda em todo mundo quando alguem entra num duto.
/// Todos (com o mod) anotam a entrada pra seta; so o HOST agenda a morte.
/// </summary>
[HarmonyPatch(typeof(Vent), nameof(Vent.EnterVent))]
public static class EnterVentPatch
{
    public static void Postfix(Vent __instance, PlayerControl pc)
    {
        try
        {
            if (!VentVascoPlugin.Ativado.Value) return;
            if (ShipStatus.Instance == null) return;
            if (pc == null || pc.Data == null) return;
            if (pc.Data.IsDead || pc.Data.Disconnected) return;

            if (!VentVascoPlugin.ImpostorTambem.Value && pc.Data.Role != null && pc.Data.Role.IsImpostor)
                return;

            var pos = __instance.transform.position;
            pos.z = 0f;
            Rastreio.AnotarEntrada(pc.PlayerId, pos);

            if (AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost)
                Rastreio.AgendarMorte(pc.PlayerId);
        }
        catch (Exception e)
        {
            VentVascoPlugin.Logger.LogWarning("Erro no EnterVent: " + e.Message);
        }
    }
}

/// <summary>
/// Roda todo frame (o HudManager existe inclusive durante reuniao),
/// por isso a morte atrasada funciona mesmo se alguem chamar reuniao.
/// </summary>
[HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
public static class HudUpdatePatch
{
    private static bool _logou;

    public static void Postfix()
    {
        try
        {
            Rastreio.Tick();
        }
        catch (Exception e)
        {
            if (_logou) return;
            _logou = true;
            VentVascoPlugin.Logger.LogWarning("Erro no Tick: " + e);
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
                segundo = ParseFlags(ps[1].ParameterType);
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

    private static object ParseFlags(Type tipo)
    {
        foreach (var texto in new[] { "Succeeded, DecisionByHost", "Succeeded" })
        {
            try { return Enum.Parse(tipo, texto); }
            catch { /* tenta o proximo */ }
        }
        return Activator.CreateInstance(tipo);
    }

    /// <summary>
    /// Se a pessoa morreu DURANTE a reuniao, avisa a tela de votacao
    /// (marca como morta) pra ela nao continuar votando.
    /// Tudo por reflexao e dentro de try pra nao quebrar nada.
    /// </summary>
    internal static void MarcarMorteNaReuniao(PlayerControl alvo)
    {
        try
        {
            var mh = MeetingHud.Instance;
            if (mh == null || mh.playerStates == null) return;

            var estados = mh.playerStates;
            for (int i = 0; i < estados.Length; i++)
            {
                object ps = estados[i];
                if (ps == null) continue;
                var t = ps.GetType();

                var idProp = t.GetProperty("TargetPlayerId");
                if (idProp == null) continue;
                if (Convert.ToInt32(idProp.GetValue(ps)) != alvo.PlayerId) continue;

                var amDead = t.GetProperty("AmDead");
                if (amDead != null && amDead.CanWrite) amDead.SetValue(ps, true);

                foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (m.Name != "SetDead") continue;
                    var parms = m.GetParameters();
                    var args = new object[parms.Length];
                    bool ok = true;
                    for (int k = 0; k < parms.Length; k++)
                    {
                        if (parms[k].ParameterType != typeof(bool)) { ok = false; break; }
                        args[k] = parms[k].Name != null &&
                                  parms[k].Name.IndexOf("dead", StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                    if (!ok) continue;
                    m.Invoke(ps, args);
                    break;
                }
            }
        }
        catch (Exception e)
        {
            VentVascoPlugin.Logger.LogWarning("Nao consegui marcar morte na reuniao: " + e.Message);
        }
    }
}
