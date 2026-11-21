using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;

// op qa-sign-inventory: every road / wayfinding sign in the scene (legacy TextMesh and TMP world text outside the
// car, HUD and menus, plus sign-named objects) with text, world pose and size -> Artifacts/Signs/inventory.txt.
public static partial class WorldBuilder
{
    static string QaSignInventory()
    {
        var sb = new StringBuilder();
        string Path(Transform t) { var s = t.name; for (var p = t.parent; p; p = p.parent) s = p.name + "/" + s; return s; }
        bool Excluded(Transform t)
        {
            for (var p = t; p; p = p.parent)
            {
                string n = p.name;
                if (n.StartsWith("Patrol inspired SUV") || n.StartsWith("XR Experience") || n.StartsWith("XR HUD") || n.StartsWith("Menu:") || n.Contains("cluster") || n.Contains("Cluster")) return true;
            }
            return false;
        }
        sb.AppendLine("== Legacy TextMesh (world) ==");
        foreach (var tm in Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(t => !Excluded(t.transform)))
        {
            var r = tm.GetComponent<Renderer>();
            sb.AppendLine($"[{(tm.gameObject.activeInHierarchy ? "on" : "off")}] '{tm.text.Replace("\n", "\\n")}' font={(tm.font ? tm.font.name : "NULL")} size={tm.characterSize}x{tm.fontSize} pos={tm.transform.position:F1} rotY={tm.transform.eulerAngles.y:0} bounds={(r ? r.bounds.size.ToString("F2") : "-")} path={Path(tm.transform)}");
        }
        sb.AppendLine("== TMP world text ==");
        foreach (var tp in Object.FindObjectsByType<TextMeshPro>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(t => !Excluded(t.transform)))
            sb.AppendLine($"[{(tp.gameObject.activeInHierarchy ? "on" : "off")}] '{tp.text.Replace("\n", "\\n")}' size={tp.fontSize:0.00} pos={tp.transform.position:F1} rotY={tp.transform.eulerAngles.y:0} path={Path(tp.transform)}");
        sb.AppendLine("== Sign-named objects ==");
        foreach (var go in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                     .Where(t => !Excluded(t) && (t.name.Contains("sign") || t.name.Contains("Sign") || t.name.StartsWith("Wayfinding") || t.name.Contains("plate")))
                     .GroupBy(t => System.Text.RegularExpressions.Regex.Replace(t.name, @"\d+", "#")))
        {
            var first = go.First(); var r = first.GetComponent<Renderer>();
            sb.AppendLine($"{go.Count()} x '{go.Key}' e.g. pos={first.position:F1} rotY={first.eulerAngles.y:0} bounds={(r ? r.bounds.size.ToString("F2") : "-")} path={Path(first)}");
        }
        System.IO.Directory.CreateDirectory("Artifacts/Signs");
        System.IO.File.WriteAllText("Artifacts/Signs/inventory.txt", sb.ToString());
        return sb.ToString();
    }
}
