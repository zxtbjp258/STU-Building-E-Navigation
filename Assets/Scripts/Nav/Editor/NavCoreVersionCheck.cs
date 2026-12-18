using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class NavCoreVersionCheck
{
    static NavCoreVersionCheck()
    {
        Debug.Log("navcore " + NavCore.Version());
    }
}
