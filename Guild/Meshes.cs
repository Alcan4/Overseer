using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using UnityEngine;

namespace Overseer.Guild;

/// <summary>
/// The ledger and the adventurers, from the mod's own file that models/build_ledger.py writes. Sitting and standing are meshes of their
/// own, so an adventurer is two objects and nothing has to be bent while the game runs.
/// </summary>
internal static class Meshes
{
    public const int Ledger = 0, Sitting = 1, Standing = 2, Heads = 3;
    private const int Count = Heads + GuildState.Members, VertexSize = 13; // place 3 x short, normal 3 x sbyte, texture 2 x ushort

    /// <summary>The neck: where the head turns, above the floor or, sitting, above the seat.</summary>
    public static readonly Vector3 Neck = new(0f, 0.535f, 0.01f), NeckSitting = new(0f, 0.335f, 0.01f);

    private static readonly Color[] eyes = { new(0.65f, 0.92f, 1f), new(0.72f, 0.48f, 1f), new(0.95f, 0.62f, 0.2f), new(0.4f, 0.95f, 0.75f) };

    private static Mesh[] meshes = Array.Empty<Mesh>();
    public static Material[] LedgerLook { get; private set; } = Array.Empty<Material>();
    private static readonly Material[][] looks = new Material[GuildState.Members][];

    public static bool Ready => meshes.Length > 0;
    public static Mesh Get(int which) => meshes[which];
    public static Material[] Look(int who) => looks[who];

    /// <summary>While the world loads. The shader is the game's own for pieces.</summary>
    public static bool Load(Shader shader)
    {
        if (Ready) return true;
        byte[] data = Read("models");
        if (data.Length == 0 || data[0] != Count || Picture("atlas", true) is not { } texture) return false;
        texture.filterMode = FilterMode.Point;
        var body = new Material(shader) { name = "overseer guild", mainTexture = texture };
        Material Glow(Color color)
        {
            var glow = new Material(body) { name = "overseer guild glow", color = color };
            glow.EnableKeyword("_EMISSION");
            if (glow.HasProperty("_EmissionMap")) glow.SetTexture("_EmissionMap", texture);
            if (glow.HasProperty("_EmissionColor")) glow.SetColor("_EmissionColor", color * 0.8f);
            return glow;
        }

        LedgerLook = new[] { body, Glow(Color.white) };
        for (int i = 0; i < looks.Length; i++) looks[i] = new[] { body, Glow(eyes[i]) };
        var all = new Mesh[Count];
        int at = 1;
        for (int i = 0; i < Count; i++) all[i] = One(data, ref at);
        meshes = all;
        return true;
    }

    public static Sprite? Icon(string name) =>
        Picture(name, false) is { } texture ? Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f)) : null;

    /// <summary>Width, height, bytes per pixel, and then the pixels, packed.</summary>
    private static Texture2D? Picture(string name, bool small)
    {
        byte[] file = Read(name);
        if (file.Length < 6) return null;
        using var packed = new DeflateStream(new MemoryStream(file, 5, file.Length - 5), CompressionMode.Decompress);
        using var pixels = new MemoryStream();
        packed.CopyTo(pixels);
        int width = BitConverter.ToUInt16(file, 0), height = BitConverter.ToUInt16(file, 2);
        var colors = new Color32[width * height];
        byte[] all = pixels.ToArray();
        for (int i = 0, at = 0; i < colors.Length; i++, at += file[4]) colors[i] = new Color32(all[at], all[at + 1], all[at + 2], file[4] > 3 ? all[at + 3] : (byte)255);
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, small) { name = "overseer guild " + name };
        texture.SetPixels32(colors);
        texture.Apply(small, true);
        return texture;
    }

    private static byte[] Read(string name)
    {
        using Stream? file = Assembly.GetExecutingAssembly().GetManifestResourceStream("Overseer.assets.guild_" + name);
        if (file == null) return Array.Empty<byte>();
        using var all = new MemoryStream();
        file.CopyTo(all);
        return all.ToArray();
    }

    /// <summary>What is plain is the first part of the mesh, what glows the second.</summary>
    private static Mesh One(byte[] data, ref int at)
    {
        int Number(int from) => BitConverter.ToUInt16(data, from);
        var places = new Vector3[Number(at)];
        var normals = new Vector3[places.Length];
        var uvs = new Vector2[places.Length];
        int plain = Number(at + 2), glowing = Number(at + 4);
        at += 6;
        for (int i = 0; i < places.Length; i++, at += VertexSize)
        {
            places[i] = new Vector3(BitConverter.ToInt16(data, at), BitConverter.ToInt16(data, at + 2), BitConverter.ToInt16(data, at + 4)) / 20000f;
            normals[i] = new Vector3((sbyte)data[at + 6], (sbyte)data[at + 7], (sbyte)data[at + 8]).normalized;
            uvs[i] = new Vector2(Number(at + 9), Number(at + 11)) / 65535f;
        }

        var mesh = new Mesh { name = "overseer guild", vertices = places, normals = normals, uv = uvs, subMeshCount = 2 };
        for (int part = 0; part < 2; part++)
        {
            var corners = new int[part == 0 ? plain : glowing];
            for (int i = 0; i < corners.Length; i++, at += 2) corners[i] = Number(at);
            mesh.SetTriangles(corners, part);
        }

        mesh.RecalculateTangents();
        return mesh;
    }
}
