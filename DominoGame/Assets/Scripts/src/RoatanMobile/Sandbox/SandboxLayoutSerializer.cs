using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Serializable JSON snapshot of a Domino Sandbox Studio table layout, camera view, and tile transforms.
/// Can be persisted to Application.persistentDataPath/sandbox_layouts or copied to the clipboard
/// to calibrate RoatanBoardView.cs.
/// </summary>
[Serializable]
public class SandboxLayoutSnapshot
{
    public string LayoutName;
    public string SavedAtUtc;
    public SandboxTableConfig TableConfig;
    public float CameraZoom = 1f;
    public Vector2 CameraPan;
    public List<SandboxTileData> Tiles = new List<SandboxTileData>();

    public SandboxLayoutSnapshot()
    {
        LayoutName = "Untitled Layout";
        SavedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
        TableConfig = new SandboxTableConfig();
        CameraZoom = 1f;
        CameraPan = Vector2.zero;
        Tiles = new List<SandboxTileData>();
    }
}

/// <summary>
/// Summary metadata entry for displaying saved sandbox layouts in the Load modal.
/// </summary>
public struct SandboxSavedLayoutInfo
{
    public string FileName;
    public string FilePath;
    public string LayoutName;
    public string SavedAtUtc;
    public int TileCount;
}

/// <summary>
/// Self-contained JSON persistence & clipboard exporter for Domino Sandbox Studio layouts.
/// Stores named .json files under Path.Combine(Application.persistentDataPath, "sandbox_layouts").
/// </summary>
public static class SandboxLayoutSerializer
{
    private const string FolderName = "sandbox_layouts";

    public static string LayoutsDirectory => Path.Combine(Application.persistentDataPath, FolderName);

    public static string ToJson(SandboxLayoutSnapshot snapshot, bool prettyPrint = true)
    {
        if (snapshot == null) return "{}";
        return JsonUtility.ToJson(snapshot, prettyPrint);
    }

    public static SandboxLayoutSnapshot FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        return JsonUtility.FromJson<SandboxLayoutSnapshot>(json);
    }

    /// <summary>
    /// Serializes the layout snapshot to pretty-printed JSON and copies it directly to the system clipboard.
    /// </summary>
    public static string CopySnapshotJsonToClipboard(SandboxLayoutSnapshot snapshot)
    {
        string json = ToJson(snapshot, prettyPrint: true);
        GUIUtility.systemCopyBuffer = json;
        return json;
    }

    public static bool SaveLayout(SandboxLayoutSnapshot snapshot, out string savedFilePath, out string error)
    {
        savedFilePath = null;
        error = null;

        if (snapshot == null)
        {
            error = "Layout snapshot was null.";
            return false;
        }

        try
        {
            string dir = LayoutsDirectory;
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string cleanName = string.IsNullOrWhiteSpace(snapshot.LayoutName)
                ? $"Layout_{DateTime.UtcNow:yyyyMMdd_HHmmss}"
                : snapshot.LayoutName.Trim();
            snapshot.LayoutName = cleanName;
            snapshot.SavedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");

            string safeFileStem = SanitizeFileName(cleanName);
            savedFilePath = Path.Combine(dir, safeFileStem + ".json");

            string json = ToJson(snapshot, prettyPrint: true);
            File.WriteAllText(savedFilePath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static List<SandboxSavedLayoutInfo> ListSavedLayouts()
    {
        List<SandboxSavedLayoutInfo> results = new List<SandboxSavedLayoutInfo>();
        try
        {
            string dir = LayoutsDirectory;
            if (!Directory.Exists(dir)) return results;

            string[] files = Directory.GetFiles(dir, "*.json", SearchOption.TopDirectoryOnly);
            Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));

            for (int i = 0; i < files.Length; i++)
            {
                string path = files[i];
                string fileName = Path.GetFileNameWithoutExtension(path);
                string layoutName = fileName;
                string savedAt = File.GetLastWriteTimeUtc(path).ToString("yyyy-MM-dd HH:mm 'UTC'");
                int tileCount = 0;

                try
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    SandboxLayoutSnapshot parsed = FromJson(json);
                    if (parsed != null)
                    {
                        if (!string.IsNullOrWhiteSpace(parsed.LayoutName)) layoutName = parsed.LayoutName;
                        if (!string.IsNullOrWhiteSpace(parsed.SavedAtUtc)) savedAt = parsed.SavedAtUtc;
                        tileCount = parsed.Tiles != null ? parsed.Tiles.Count : 0;
                    }
                }
                catch
                {
                    // Keep file fallback metadata if an individual JSON file is malformed
                }

                results.Add(new SandboxSavedLayoutInfo
                {
                    FileName = fileName,
                    FilePath = path,
                    LayoutName = layoutName,
                    SavedAtUtc = savedAt,
                    TileCount = tileCount
                });
            }
        }
        catch
        {
            // Return whatever was collected safely
        }

        return results;
    }

    public static bool TryLoadLayout(string filePath, out SandboxLayoutSnapshot snapshot, out string error)
    {
        snapshot = null;
        error = null;

        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            error = "Layout file not found.";
            return false;
        }

        try
        {
            string json = File.ReadAllText(filePath, Encoding.UTF8);
            snapshot = FromJson(json);
            if (snapshot == null)
            {
                error = "Failed to parse layout JSON.";
                return false;
            }
            if (snapshot.Tiles == null) snapshot.Tiles = new List<SandboxTileData>();
            if (snapshot.TableConfig == null) snapshot.TableConfig = new SandboxTableConfig();
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static bool DeleteLayout(string filePath, out string error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(filePath))
        {
            error = "Invalid file path.";
            return false;
        }

        try
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string SanitizeFileName(string rawName)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        StringBuilder sb = new StringBuilder(rawName.Length);
        for (int i = 0; i < rawName.Length; i++)
        {
            char ch = rawName[i];
            bool bad = ch == '.' && i == 0;
            if (!bad)
            {
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (ch == invalid[j])
                    {
                        bad = true;
                        break;
                    }
                }
            }
            sb.Append(bad ? '_' : ch);
        }
        string cleaned = sb.ToString().Trim();
        return string.IsNullOrEmpty(cleaned) ? $"Layout_{DateTime.UtcNow:yyyyMMdd_HHmmss}" : cleaned;
    }
}
