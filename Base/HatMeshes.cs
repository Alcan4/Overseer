using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Overseer.Base;

/// <summary>
/// The hats that belong to no station, from the mod's own file: models/build_minion.py writes it. A mesh is made when a
/// minion first wears that hat, and all of them share the model's materials.
/// </summary>
internal static class HatMeshes
{
    private const int VertexSize = 13; // place 3 x short, normal 3 x sbyte, texture 2 x ushort

    private static byte[] data = Array.Empty<byte>();
    private static readonly int[] starts = new int[Roles.Hats - Roles.Count];

    /// <summary>Reads the file and notes where each hat starts.</summary>
    public static void Load()
    {
        using Stream? file = Assembly.GetExecutingAssembly().GetManifestResourceStream("Overseer.assets.hats");
        if (file == null) return;
        var all = new byte[file.Length];
        int read = 0;
        for (int n; read < all.Length && (n = file.Read(all, read, all.Length - read)) > 0;) read += n;
        if (read < all.Length || all[0] != starts.Length) return;
        for (int i = 0, at = 1; i < starts.Length; i++)
        {
            starts[i] = at;
            at += 6 + Count(all, at) * VertexSize + (Count(all, at + 2) + Count(all, at + 4)) * 2;
        }

        data = all;
    }

    private static int Count(byte[] from, int at) => BitConverter.ToUInt16(from, at);

    /// <summary>The plain part is the first submesh and what glows, if anything does, the second. Throws when the file isn't there, like a missing part of the model.</summary>
    public static Mesh Get(int hat)
    {
        if (data.Length == 0) throw new Exception("no hats");
        int at = starts[hat];
        var places = new Vector3[Count(data, at)];
        var normals = new Vector3[places.Length];
        var uvs = new Vector2[places.Length];
        int plain = Count(data, at + 2), glowing = Count(data, at + 4);
        at += 6;
        for (int i = 0; i < places.Length; i++, at += VertexSize)
        {
            places[i] = new Vector3(Short(at), Short(at + 2), Short(at + 4)) / 20000f;
            normals[i] = new Vector3((sbyte)data[at + 6], (sbyte)data[at + 7], (sbyte)data[at + 8]).normalized;
            uvs[i] = new Vector2(Count(data, at + 9), Count(data, at + 11)) / 65535f;
        }

        var mesh = new Mesh { name = "hat_" + Roles.Hat[Roles.Count + hat], vertices = places, normals = normals, uv = uvs, subMeshCount = glowing > 0 ? 2 : 1 };
        mesh.SetTriangles(Triangles(at, plain), 0);
        if (glowing > 0) mesh.SetTriangles(Triangles(at + plain * 2, glowing), 1);
        mesh.UploadMeshData(true);
        return mesh;
    }

    private static float Short(int at) => BitConverter.ToInt16(data, at);

    private static int[] Triangles(int at, int count)
    {
        var corners = new int[count];
        for (int i = 0; i < count; i++) corners[i] = Count(data, at + i * 2);
        return corners;
    }
}
