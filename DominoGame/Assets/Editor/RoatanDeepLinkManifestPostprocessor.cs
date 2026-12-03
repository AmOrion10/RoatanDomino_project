#if UNITY_ANDROID
using System;
using System.IO;
using System.Xml;

using UnityEditor.Android;
using UnityEngine;

/// <summary>
/// Automatically registers the roatandomino://auth OAuth deep-link intent-filter
/// on UnityPlayerActivity inside AndroidManifest.xml during Android Gradle export.
/// </summary>
public class RoatanDeepLinkManifestPostprocessor : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 10;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        string manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
        if (!File.Exists(manifestPath))
        {
            Debug.LogWarning($"[RoatanDeepLink] AndroidManifest.xml not found at '{manifestPath}'.");
            return;
        }

        try
        {
            XmlDocument doc = new XmlDocument();
            doc.Load(manifestPath);

            const string androidNs = "http://schemas.android.com/apk/res/android";
            XmlNodeList activities = doc.GetElementsByTagName("activity");
            XmlElement targetActivity = null;
            foreach (XmlNode node in activities)
            {
                if (node is XmlElement el)
                {
                    string name = el.GetAttribute("name", androidNs);
                    if (!string.IsNullOrEmpty(name) && name.Contains("UnityPlayerActivity"))
                    {
                        targetActivity = el;
                        break;
                    }
                }
            }

            if (targetActivity == null && activities.Count > 0)
            {
                targetActivity = activities[0] as XmlElement;
            }

            if (targetActivity == null)
            {
                Debug.LogWarning("[RoatanDeepLink] No <activity> found in AndroidManifest.xml.");
                return;
            }

            bool modified = false;

            // Inject roatandomino://auth deep-link intent-filter if not already present
            if (!targetActivity.InnerXml.Contains("roatandomino"))
            {
                XmlElement intentFilter = doc.CreateElement("intent-filter");

                XmlElement action = doc.CreateElement("action");
                action.SetAttribute("name", androidNs, "android.intent.action.VIEW");
                intentFilter.AppendChild(action);

                XmlElement catDefault = doc.CreateElement("category");
                catDefault.SetAttribute("name", androidNs, "android.intent.category.DEFAULT");
                intentFilter.AppendChild(catDefault);

                XmlElement catBrowsable = doc.CreateElement("category");
                catBrowsable.SetAttribute("name", androidNs, "android.intent.category.BROWSABLE");
                intentFilter.AppendChild(catBrowsable);

                XmlElement data = doc.CreateElement("data");
                data.SetAttribute("scheme", androidNs, "roatandomino");
                data.SetAttribute("host", androidNs, "auth");
                intentFilter.AppendChild(data);

                targetActivity.AppendChild(intentFilter);
                modified = true;
                Debug.Log("[RoatanDeepLink] Injected roatandomino://auth intent-filter into AndroidManifest.xml.");
            }

            // Android 12+ (API 31+) requires android:exported on any component declaring an <intent-filter>
            int exportedFixes = EnsureExportedOnIntentFilterComponents(doc, androidNs);
            if (exportedFixes > 0)
            {
                modified = true;
                Debug.Log($"[RoatanDeepLink] Added android:exported=\"true\" to {exportedFixes} manifest component(s) with <intent-filter> in '{manifestPath}'.");
            }

            // Ensure cleartext HTTP (http://192.168.x.x:5000/api/config) is permitted for LAN dev testing
            if (EnsureCleartextTrafficAllowed(doc, androidNs))
            {
                modified = true;
                Debug.Log($"[RoatanDeepLink] Enabled android:usesCleartextTraffic=\"true\" in '{manifestPath}'.");
            }

            if (modified)
            {
                doc.Save(manifestPath);
            }

            // Also validate launcher module AndroidManifest.xml if present in the exported Gradle project
            string launcherManifestPath = Path.GetFullPath(Path.Combine(path, "..", "launcher", "src", "main", "AndroidManifest.xml"));
            if (File.Exists(launcherManifestPath) && !string.Equals(launcherManifestPath, Path.GetFullPath(manifestPath), StringComparison.OrdinalIgnoreCase))
            {
                XmlDocument launcherDoc = new XmlDocument();
                launcherDoc.Load(launcherManifestPath);
                bool launcherModified = false;
                int launcherExportedFixes = EnsureExportedOnIntentFilterComponents(launcherDoc, androidNs);
                if (launcherExportedFixes > 0)
                {
                    launcherModified = true;
                    Debug.Log($"[RoatanDeepLink] Added android:exported=\"true\" to {launcherExportedFixes} manifest component(s) with <intent-filter> in '{launcherManifestPath}'.");
                }
                if (EnsureCleartextTrafficAllowed(launcherDoc, androidNs))
                {
                    launcherModified = true;
                    Debug.Log($"[RoatanDeepLink] Enabled android:usesCleartextTraffic=\"true\" in '{launcherManifestPath}'.");
                }
                if (launcherModified)
                {
                    launcherDoc.Save(launcherManifestPath);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[RoatanDeepLink] Failed to postprocess AndroidManifest.xml: {ex.Message}");
        }
    }

    private static int EnsureExportedOnIntentFilterComponents(XmlDocument doc, string androidNs)
    {
        if (doc == null)
        {
            return 0;
        }

        int updatedCount = 0;
        string[] componentTags = { "activity", "activity-alias", "service", "receiver" };
        foreach (string tag in componentTags)
        {
            XmlNodeList components = doc.GetElementsByTagName(tag);
            foreach (XmlNode node in components)
            {
                if (node is XmlElement el && HasIntentFilter(el))
                {
                    string existingExported = el.GetAttribute("exported", androidNs);
                    if (string.IsNullOrWhiteSpace(existingExported))
                    {
                        el.SetAttribute("exported", androidNs, "true");
                        updatedCount++;
                    }
                }
            }
        }

        return updatedCount;
    }

    private static bool EnsureCleartextTrafficAllowed(XmlDocument doc, string androidNs)
    {
        if (doc == null)
        {
            return false;
        }

        XmlNodeList apps = doc.GetElementsByTagName("application");
        if (apps.Count == 0 || !(apps[0] is XmlElement appEl))
        {
            return false;
        }

        string existing = appEl.GetAttribute("usesCleartextTraffic", androidNs);
        if (string.Equals(existing, "true", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        appEl.SetAttribute("usesCleartextTraffic", androidNs, "true");
        return true;
    }

    private static bool HasIntentFilter(XmlElement component)
    {
        foreach (XmlNode child in component.ChildNodes)
        {
            if (child is XmlElement childEl && string.Equals(childEl.LocalName, "intent-filter", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
#endif
