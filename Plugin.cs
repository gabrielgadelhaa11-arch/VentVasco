using System;
using System.Collections.Generic;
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
    public const string Versao = "1.2.0";

    internal static ManualLogSource Logger;
    internal static ConfigEntry<bool> Ativado;
    internal static ConfigEntry<bool> ImpostorTambem;
    internal static ConfigEntry<float> Atraso;
    internal static ConfigEntry<bool> SairDoDutoAntes;
    internal static ConfigEntry<string> Assassino;

    public override void Load()
    {
        Logger = Log;

        Ativado = Config.Bind("Geral", "Ativado", true,
            "Liga/desliga o mod. Quem entrar no duto vai de vasco.");
        ImpostorTambem = Config.Bind("Geral", "ImpostorTambem", true,
            "Se false, o impostor pode usar o duto de boa e so os outros morrem.");
        Atraso = Config.Bind("Geral", "AtrasoSegundos", 1.0f,
            "Quantos segundos depois de entrar no duto a pessoa morre (so o host usa).");

        SairDoDutoAntes = Config.Bind("Anticheat", "SairDoDutoAntes", true,
            "Tira a pessoa do duto antes de matar (matar alguem DENTRO do duto nunca acontece no jogo normal " +
            "e o anticheat do servidor pode kickar o host por isso). Se true, o corpo aparece fora do duto.");
        Assassino = Config.Bind("Anticheat", "Assassino", "Vitima",
            new ConfigDescription(
                "Quem aparece como 'matador' no pacote de morte. 'Vitima' = a propria pessoa (suicidio). " +
                "'Impostor' = um impostor vivo qualquer (parece uma kill normal). Se der kick, tenta trocar.",
                new AcceptableValueList<string>("Vitima", "Impostor")));

        try
        {
            var harmony = new Harmony(Id);
            harmony.PatchAll();
            LogDesconexao.Aplicar(harmony); // opcional: so pra descobrir o motivo de kicks
            Log.LogInfo("VentVasco " + Versao + " carregado! Quem entrar no duto vai de vasco.");
        }
        catch (Exception e)
        {
            Log.LogError("Falha ao aplicar os patches: " + e);
        }
    }
}

/// <summary>
/// Roda em todo mundo quando alguem entra num duto, mas so o HOST agenda a morte.
/// </summary>
[HarmonyPatch(typeof(Vent), nameof(Vent.EnterVent))]
public static class EnterVentPatch
{
    public static void Postfix(Vent __instance, PlayerControl pc)
    {
        try
        {
            if (!VentVascoPlugin.Ativado.Value) return;
            if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
            if (ShipStatus.Instance == null) return;
            if (pc == null || pc.Data == null) return;
            if (pc.Data.IsDead || pc.Data.Disconnected) return;

            if (!VentVascoPlugin.ImpostorTambem.Value && pc.Data.Role != null && pc.Data.Role.IsImpostor)
                return;

            Rastreio.AgendarMorte(pc.PlayerId, __instance.Id);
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

/// <summary>
/// Escreve no log o MOTIVO quando voce cai/e kickado da sala.
/// Isolado em try/catch: se nao achar o metodo, o mod funciona igual.
/// </summary>
internal static class LogDesconexao
{
    internal static void Aplicar(Harmony harmony)
    {
        try
        {
            var postfix = new HarmonyMethod(typeof(LogDesconexao).GetMethod(nameof(Postfix),
                BindingFlags.Static | BindingFlags.NonPublic));

            var nomes = new HashSet<string> { "HandleDisconnect", "OnDisconnected" };
            int count = 0;

            foreach (var tipo in new[] { AccessTools.TypeByName("InnerNet.InnerNetClient"), typeof(AmongUsClient) })
            {
                if (tipo == null) continue;
                foreach (var m in AccessTools.GetDeclaredMethods(tipo))
                {
                    if (!nomes.Contains(m.Name) || m.IsAbstract) continue;
                    try
                    {
                        harmony.Patch(m, postfix: postfix);
                        count++;
                    }
                    catch (Exception e)
                    {
                        VentVascoPlugin.Logger.LogDebug("Nao deu pra logar " + tipo.Name + "." + m.Name + ": " + e.Message);
                    }
                }
            }

            VentVascoPlugin.Logger.LogInfo("Log de desconexao ligado em " + count + " metodo(s).");
        }
        catch (Exception e)
        {
            VentVascoPlugin.Logger.LogDebug("Log de desconexao indisponivel: " + e.Message);
        }
    }

    private static void Postfix(MethodBase __originalMethod, object[] __args)
    {
        try
        {
            VentVascoPlugin.Logger.LogWarning("DESCONEXAO em " + __originalMethod.DeclaringType?.Name + "." +
                __originalMethod.Name + "(" + string.Join(", ", __args ?? Array.Empty<object>()) + ")");
        }
        catch { /* nunca atrapalhar */ }
    }
}

internal static class Vasco
{
    /// <summary>
    /// Manda o RPC de morte por reflexao, porque a assinatura do RpcMurderPlayer
    /// muda de versao pra versao do Among Us (bool, MurderResultFlags, etc).
    /// </summary>
    internal static void Matar(PlayerControl assassino, PlayerControl alvo, bool semSnap)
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
                segundo = ParseFlags(ps[1].ParameterType, semSnap);
            else
                continue;

            VentVascoPlugin.Logger.LogInfo("Matando " + alvo.PlayerId + " (assassino " + assassino.PlayerId +
                ") via RpcMurderPlayer(" + ps[1].ParameterType.Name + " = " + segundo + ")");
            m.Invoke(assassino, new object[] { alvo, segundo });
            return;
        }

        // Fallback pra versoes que so tem MurderPlayer(alvo)
        var simples = typeof(PlayerControl).GetMethod("MurderPlayer", new[] { typeof(PlayerControl) });
        if (simples != null)
        {
            VentVascoPlugin.Logger.LogInfo("Matando " + alvo.PlayerId + " via MurderPlayer(alvo)");
            simples.Invoke(assassino, new object[] { alvo });
            return;
        }

        VentVascoPlugin.Logger.LogWarning("Metodo de matar nao achado nessa versao do jogo.");
    }

    private static object ParseFlags(Type tipo, bool semSnap)
    {
        var tentativas = semSnap
            ? new[] { "Succeeded, DecisionByHost, NoSnap", "Succeeded, DecisionByHost", "Succeeded" }
            : new[] { "Succeeded, DecisionByHost", "Succeeded" };

        foreach (var texto in tentativas)
        {
            try { return Enum.Parse(tipo, texto); }
            catch { /* tenta o proximo */ }
        }
        return Activator.CreateInstance(tipo);
    }

    /// <summary>Tira a pessoa do duto de forma "oficial" (RPC do proprio jogo).</summary>
    internal static void TirarDoDuto(PlayerControl alvo, int ventId)
    {
        try
        {
            var fisica = alvo.MyPhysics;
            if (fisica == null) return;
            var m = fisica.GetType().GetMethod("RpcBootFromVent", new[] { typeof(int) });
            if (m == null)
            {
                VentVascoPlugin.Logger.LogWarning("RpcBootFromVent nao encontrado.");
                return;
            }
            VentVascoPlugin.Logger.LogInfo("Tirando " + alvo.PlayerId + " do duto " + ventId);
            m.Invoke(fisica, new object[] { ventId });
        }
        catch (Exception e)
        {
            VentVascoPlugin.Logger.LogWarning("Erro ao tirar do duto: " + e.Message);
        }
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
