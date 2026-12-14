using System;
using System.Collections.Generic;
using UnityEngine;

namespace VentVasco;

internal class EntradaDuto
{
    public byte Id;
    public float Quando;
    public Vector3 Duto;
}

internal class SetaAtiva
{
    public byte VitimaId;
    public Vector3 Alvo;
    public float Fim; // 0 = sem fim
    public GameObject Obj;
    public SpriteRenderer Rend;
}

/// <summary>
/// - Host: agenda a morte X segundos depois da entrada no duto (roda mesmo em reuniao).
/// - Todos com o mod: detectam quem morreu logo depois de entrar no duto e criam a seta.
/// - A seta so aparece pra quem JA morreu por duto.
/// </summary>
internal static class Rastreio
{
    private static readonly Dictionary<byte, EntradaDuto> Entradas = new();
    private static readonly Dictionary<byte, float> Pendentes = new(); // id -> hora da morte
    private static readonly HashSet<byte> MortosPorDuto = new();
    private static readonly List<SetaAtiva> Setas = new();
    private static Sprite _sprite;

    internal static void AnotarEntrada(byte id, Vector3 pos)
    {
        Entradas[id] = new EntradaDuto { Id = id, Quando = Time.time, Duto = pos };
    }

    internal static void AgendarMorte(byte id)
    {
        if (Pendentes.ContainsKey(id)) return;
        float atraso = Mathf.Max(0f, VentVascoPlugin.Atraso.Value);
        Pendentes[id] = Time.time + atraso;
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

    internal static void Tick()
    {
        if (ShipStatus.Instance == null)
        {
            Limpar();
            return;
        }

        float agora = Time.time;

        if (AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost)
            ProcessarMortesPendentes(agora);

        ProcessarMortesDetectadas(agora);
        AtualizarSetas(agora);
    }

    private static void Limpar()
    {
        if (Entradas.Count == 0 && Pendentes.Count == 0 && MortosPorDuto.Count == 0 && Setas.Count == 0)
            return;

        Entradas.Clear();
        Pendentes.Clear();
        MortosPorDuto.Clear();
        foreach (var s in Setas)
            if (s.Obj != null) UnityEngine.Object.Destroy(s.Obj);
        Setas.Clear();
    }

    // ---------- HOST: mata depois do atraso ----------
    private static void ProcessarMortesPendentes(float agora)
    {
        if (Pendentes.Count == 0) return;

        var prontos = new List<byte>();
        foreach (var kv in Pendentes)
            if (agora >= kv.Value) prontos.Add(kv.Key);

        foreach (var id in prontos)
        {
            Pendentes.Remove(id);
            if (!VentVascoPlugin.Ativado.Value) continue;

            var p = Achar(id);
            if (p == null || p.Data == null) continue;
            if (p.Data.IsDead || p.Data.Disconnected) continue;

            try
            {
                Vasco.Matar(p);
                // Mesmo com reuniao rolando, a pessoa morre.
                if (MeetingHud.Instance != null)
                    Vasco.MarcarMorteNaReuniao(p);
            }
            catch (Exception e)
            {
                VentVascoPlugin.Logger.LogWarning("Erro ao matar: " + e.Message);
            }
        }
    }

    // ---------- TODOS: percebe a morte e cria a seta ----------
    private static void ProcessarMortesDetectadas(float agora)
    {
        if (Entradas.Count == 0) return;

        float janela = Mathf.Max(0f, VentVascoPlugin.Atraso.Value) + 3f;
        var resolvidos = new List<byte>();

        foreach (var kv in Entradas)
        {
            var p = Achar(kv.Key);
            if (p == null || p.Data == null) { resolvidos.Add(kv.Key); continue; }

            if (p.Data.IsDead)
            {
                resolvidos.Add(kv.Key);
                if (agora - kv.Value.Quando <= janela)
                    RegistrarMorteNoDuto(p, kv.Value);
            }
            else if (agora - kv.Value.Quando > janela)
            {
                resolvidos.Add(kv.Key); // sobreviveu (host sem o mod, etc.)
            }
        }

        foreach (var id in resolvidos) Entradas.Remove(id);
    }

    private static void RegistrarMorteNoDuto(PlayerControl vitima, EntradaDuto entrada)
    {
        MortosPorDuto.Add(vitima.PlayerId);

        if (!VentVascoPlugin.MostrarSeta.Value) return;

        var pos = vitima.transform.position;
        pos.z = 0f;
        // se por algum motivo a posicao veio zerada, usa a do duto
        if (Mathf.Abs(pos.x) < 0.001f && Mathf.Abs(pos.y) < 0.001f) pos = entrada.Duto;

        float dur = VentVascoPlugin.DuracaoSeta.Value;
        var seta = new SetaAtiva
        {
            VitimaId = vitima.PlayerId,
            Alvo = pos,
            Fim = dur > 0f ? Time.time + dur : 0f
        };

        var go = new GameObject("VentVasco_Seta");
        go.layer = 5; // UI
        var rend = go.AddComponent<SpriteRenderer>();
        rend.sprite = ObterSprite();
        rend.sortingOrder = 100;
        rend.color = CorDe(vitima);
        go.SetActive(false);

        seta.Obj = go;
        seta.Rend = rend;
        Setas.Add(seta);
    }

    // ---------- UI: seta na borda da tela ----------
    private static void AtualizarSetas(float agora)
    {
        if (Setas.Count == 0) return;

        var local = PlayerControl.LocalPlayer;
        var cam = Camera.main;

        bool euMorriNoDuto = local != null && local.Data != null && local.Data.IsDead
                             && MortosPorDuto.Contains(local.PlayerId);
        bool podeMostrar = euMorriNoDuto && cam != null && MeetingHud.Instance == null;

        for (int i = Setas.Count - 1; i >= 0; i--)
        {
            var s = Setas[i];

            if (s.Obj == null || (s.Fim > 0f && agora >= s.Fim))
            {
                if (s.Obj != null) UnityEngine.Object.Destroy(s.Obj);
                Setas.RemoveAt(i);
                continue;
            }

            bool mostrar = podeMostrar &&
                           (s.VitimaId != local.PlayerId || VentVascoPlugin.SetaDaPropriaMorte.Value);
            if (!mostrar) { s.Obj.SetActive(false); continue; }

            var vp = cam.WorldToViewportPoint(s.Alvo);
            bool naTela = vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
            if (naTela) { s.Obj.SetActive(false); continue; } // ja ta vendo o lugar

            Vector2 dir = (Vector2)(s.Alvo - cam.transform.position);
            if (dir.sqrMagnitude < 0.0001f) { s.Obj.SetActive(false); continue; }
            dir.Normalize();

            float meioAlt = cam.orthographicSize;
            float meioLar = meioAlt * cam.aspect;
            float mx = meioLar * 0.88f;
            float my = meioAlt * 0.80f;
            float sx = Mathf.Abs(dir.x) > 0.0001f ? mx / Mathf.Abs(dir.x) : float.MaxValue;
            float sy = Mathf.Abs(dir.y) > 0.0001f ? my / Mathf.Abs(dir.y) : float.MaxValue;
            float esc = Mathf.Min(sx, sy);

            s.Obj.SetActive(true);
            s.Obj.transform.position = cam.transform.position + new Vector3(dir.x * esc, dir.y * esc, 0f);
            s.Obj.transform.localScale = new Vector3(0.8f, 0.8f, 1f);
            float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            s.Obj.transform.rotation = Quaternion.Euler(0f, 0f, ang);
        }
    }

    private static Color CorDe(PlayerControl p)
    {
        try
        {
            int cor = p.Data.DefaultOutfit.ColorId;
            Color32 c = Palette.PlayerColors[cor];
            return new Color(c.r / 255f, c.g / 255f, c.b / 255f, 1f);
        }
        catch
        {
            return new Color(1f, 0.2f, 0.2f, 1f);
        }
    }

    /// <summary>Triangulo branco com contorno preto apontando pra direita (tingido depois).</summary>
    private static Sprite ObterSprite()
    {
        if (_sprite != null) return _sprite;

        const int tam = 64;
        var tex = new Texture2D(tam, tam, TextureFormat.RGBA32, false);
        for (int x = 0; x < tam; x++)
        {
            for (int y = 0; y < tam; y++)
            {
                Color c = new Color(0f, 0f, 0f, 0f);
                if (DentroTriangulo(x, y, 0f))
                    c = DentroTriangulo(x, y, 4f) ? Color.white : Color.black;
                tex.SetPixel(x, y, c);
            }
        }
        tex.filterMode = FilterMode.Bilinear;
        tex.Apply();

        const HideFlags flags = HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
        tex.hideFlags = flags;

        _sprite = Sprite.Create(tex, new Rect(0f, 0f, tam, tam), new Vector2(0.5f, 0.5f), 100f);
        _sprite.hideFlags = flags;
        return _sprite;
    }

    // ponta em (60,32), base em x=8 com altura 8..56
    private static bool DentroTriangulo(int x, int y, float margem)
    {
        float xmin = 8f + margem;
        float xmax = 60f - margem;
        if (x < xmin || x > xmax) return false;
        float meia = (60f - x) * (24f / 52f) - margem;
        return Mathf.Abs(y - 32f) <= meia;
    }
}
