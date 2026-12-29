using Microsoft.Win32;

namespace ValoTracker;

/// <summary>
/// Démarrage avec Windows (clé "Run" de l'utilisateur, sans droits administrateur).
/// Looker démarre alors caché ; Valorant fermé, il ne fait qu'un test de processus toutes les 15 s.
/// </summary>
public static class AutoStart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "Looker";

    /// <summary>État réel dans Windows, ou null s'il est illisible.</summary>
    public static bool? IsEnabled()
    {
        if (Program.Essai) return false;   // la clé appartient au Looker installé
        try { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Name) != null; }
        catch { return null; }
    }

    public static void Set(bool enabled)
    {
        if (Program.Essai) return;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key, writable: true) ?? Registry.CurrentUser.CreateSubKey(Key);
            if (enabled) k.SetValue(Name, $"\"{Application.ExecutablePath}\" --background");
            else k.DeleteValue(Name, throwOnMissingValue: false);
        }
        catch (Exception ex) { Store.Log("démarrage auto : " + ex.Message); }
    }
}
