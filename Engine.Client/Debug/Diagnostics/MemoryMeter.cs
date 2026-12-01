using Engine.Client;
using Engine.Client.Assets.Atlas;
using System;
using System.Diagnostics;

namespace Engine.Client.Debug.Diagnostics;

public static class MemoryMeter
{
    public static string GetInfo()
    {
        long managed = GC.GetTotalMemory(false);
        // Process.WorkingSet64 lists every process on the system first
        long workingSet = Environment.WorkingSet;

        var client = GameClient.Instance;
        var frame = client.FrameMeter;

        var atlasPages = GameClient.Assets.GetAllAtlasses();

        long estimatedTextureMemory = 0;
        var id = 1;
        string infoPerAtlas = string.Empty;
        foreach (var atlas in atlasPages)
        {
            var tex = atlas.Texture;
            estimatedTextureMemory += tex.Width * tex.Height * 4;
            if (infoPerAtlas == "")
                infoPerAtlas = GetAtlasInfo(atlas, id);
            else
                infoPerAtlas += $"\n{GetAtlasInfo(atlas, id)}";

            id++;
        }

        return
            $"Managed Memory: {FormatMB(managed)} Mb\n" + // project memory usage
            $"Process Memory: {FormatMB(workingSet)} Mb\n" + // entire .net/process memory usage
            $"Estimated VRAM (textures): {FormatMB(estimatedTextureMemory)} Mb\n" +
            $"Atlas Pages: ({atlasPages.Count})\n" +
            $"{infoPerAtlas}\n" +
            $"GC/s Gen0: {frame.Gen0} | Gen1: {frame.Gen1} | Gen2: {frame.Gen2} | Allocated: {FormatMB(frame.AllocatedBytes)}Mb/s";
    }

    private static string FormatMB(long bytes)
        => (bytes / 1024f / 1024f).ToString("0.00");

    private static string GetAtlasInfo(AtlasPage page, int id)
    {
        var tex = page.Texture;
        var memory = FormatMB(tex.Width * tex.Height * 4);

        return $"   > {id} | Memory: {memory}Mb | Sprite count: {page.Regions.Count}";
    }
}
