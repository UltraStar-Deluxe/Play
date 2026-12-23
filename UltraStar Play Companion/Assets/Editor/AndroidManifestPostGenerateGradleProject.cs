#if UNITY_ANDROID
using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

/**
 * Adds the ACCESS_LOCAL_NETWORK permission to the AndroidManifest.xml of the generated Gradle project of an Android build.
 * Since Android 17 (API level 37), apps that target API level 37 or higher are not allowed to send any traffic
 * to the local network (broadcast or unicast) without this permission.
 * Thus, the Companion App would not be able to find and connect to the main game.
 * The permission must also be requested at runtime, see ClientSideCompanionClientManager.
 * See https://developer.android.com/privacy-and-security/local-network-permission
 */
public class AndroidManifestPostGenerateGradleProject : IPostGenerateGradleAndroidProject
{
    private const string AndroidXmlNamespace = "http://schemas.android.com/apk/res/android";
    private const string LocalNetworkPermission = "android.permission.ACCESS_LOCAL_NETWORK";

    // Should be called later in the build, so use higher number.
    public int callbackOrder => 100;

    public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
    {
        string manifestPath = Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml");
        XmlDocument manifestDocument = new XmlDocument();
        manifestDocument.Load(manifestPath);
        XmlElement manifestElement = manifestDocument.DocumentElement;

        if (HasUsesPermission(manifestElement, LocalNetworkPermission))
        {
            return;
        }

        XmlElement usesPermissionElement = manifestDocument.CreateElement("uses-permission");
        XmlAttribute nameAttribute = manifestDocument.CreateAttribute("android", "name", AndroidXmlNamespace);
        nameAttribute.Value = LocalNetworkPermission;
        usesPermissionElement.Attributes.Append(nameAttribute);

        // Permissions are listed before the application element by convention.
        XmlNode applicationNode = manifestElement.SelectSingleNode("application");
        if (applicationNode != null)
        {
            manifestElement.InsertBefore(usesPermissionElement, applicationNode);
        }
        else
        {
            manifestElement.AppendChild(usesPermissionElement);
        }

        manifestDocument.Save(manifestPath);
        Debug.Log($"Updated '{manifestPath}' with {LocalNetworkPermission}");
    }

    private static bool HasUsesPermission(XmlElement manifestElement, string permission)
    {
        foreach (XmlNode node in manifestElement.SelectNodes("uses-permission"))
        {
            if (node is XmlElement element
                && element.GetAttribute("name", AndroidXmlNamespace) == permission)
            {
                return true;
            }
        }
        return false;
    }
}
#endif
