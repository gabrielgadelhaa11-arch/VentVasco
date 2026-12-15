using System;
using System.Collections.Generic;
using UnityEngine;

namespace VentVasco;

internal class Pendente
{
    public float Morrer;   // hora em que a pessoa deve morrer
    public int VentId;
    public bool Saiu;      // ja tirei do duto?
    public float Matar;    // hora do kill depois de tirar do duto
}

/// <summary>
/// So o host usa. Agenda a morte X segundos depois da entrada no duto.
/// Roda todo frame, inclusive em reuniao.
/// </summary>
internal static class Rastreio
{
    private static readonly Dictionary<byte, Pendente> Pendentes = new();
    private const float EsperaAposSairDuto = 0.35f;

    internal static void AgendarMorte(byte id, int ventId)
    {
        if (Pendentes.ContainsKey(id)) return;
        float atraso = Mathf.Max(0f, VentVascoPlugin.Atraso.Value);
        Pendentes[id] = new Pendente { Morrer = Time.time + atraso, VentId = ventId };
        VentVascoPlugin.Logger.LogInfo("Agendado: jogador " + id + " morre em " + atraso + "s");
    }

    internal static PlayerControl Achar(byte id)
    {
        var lista = PlayerControl.AllPlayerControls;
        if (lista == null) return null;
        for (int i = 0; i < lista.Count; i++)
        {
            var p = lista[i];
            if (p != null && p.PlayerId == id) return p;
        }
        return null;
    }

    private static PlayerControl EscolherAssassino(PlayerControl alvo)
    {
        if (VentVascoPlugin.Assassino.Value == "Impostor")
        {
            var lista = PlayerControl.AllPlayerControls;
            for (int i = 0; i < lista.Count; i++)
            {
                var p = lista[i];
                if (p == null || p.Data == null || p.PlayerId == alvo.PlayerId) continue;
                if (p.Data.IsDead || p.Data.Disconnected) continue;
                if (p.Data.Role != null && p.Data.Role.IsImpostor) return p;
            }
        }
        return alvo; // padrao (ou nao tem impostor vivo)
    }

    internal static void Tick()
    {
        if (Pendentes.Count == 0) return;

        if (ShipStatus.Instance == null ||
            AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
        {
            Pendentes.Clear();
            return;
        }

        float agora = Time.time;
        var ids = new List<byte>(Pendentes.Keys);

        foreach (var id in ids)
        {
            var pend = Pendentes[id];

            var p = Achar(id);
            if (p == null || p.Data == null || p.Data.IsDead || p.Data.Disconnected ||
                !VentVascoPlugin.Ativado.Value)
            {
                Pendentes.Remove(id);
                continue;
            }

            try
            {
                if (!pend.Saiu)
                {
                    if (agora < pend.Morrer) continue;

                    // Tira do duto antes (nao mata ninguem dentro do duto), se nao estiver em reuniao.
                    if (VentVascoPlugin.SairDoDutoAntes.Value && MeetingHud.Instance == null && p.inVent)
                    {
                        Vasco.TirarDoDuto(p, pend.VentId);
                        pend.Saiu = true;
                        pend.Matar = agora + EsperaAposSairDuto;
                        continue;
                    }
                }
                else if (agora < pend.Matar)
                {
                    continue;
                }

                Pendentes.Remove(id);
                Executar(p);
            }
            catch (Exception e)
            {
                Pendentes.Remove(id);
                VentVascoPlugin.Logger.LogWarning("Erro ao matar: " + e.Message);
            }
        }
    }

    private static void Executar(PlayerControl alvo)
    {
        var assassino = EscolherAssassino(alvo);
        Vasco.Matar(assassino, alvo, semSnap: assassino != alvo);

        // Mesmo com reuniao rolando, a pessoa morre.
        if (MeetingHud.Instance != null)
            Vasco.MarcarMorteNaReuniao(alvo);
    }
}
