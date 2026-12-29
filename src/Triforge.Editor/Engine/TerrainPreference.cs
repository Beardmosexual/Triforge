using System;
using System.IO;

namespace Triforge;

internal static class TerrainPreference
{
    private static string FileName(string folder) => Path.Combine(folder, "editor-terrain.txt");
    public static bool Read(string folder)
    {
        try
        {
            var file=FileName(folder);
            return !File.Exists(file) || File.ReadAllText(file).Trim() != "off";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
    }

    public static void Set(string folder, bool enabled)
    {
        Directory.CreateDirectory(folder);
        string file=FileName(folder);
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(temp,enabled ? "on" : "off");
            File.Move(temp,file,true);
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }
}
