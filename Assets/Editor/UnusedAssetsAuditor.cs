using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace CyclesHell.EditorTools
{
    /// <summary>
    /// Auditor seguro de dependencias y peso en disco para "Cycle's Hell".
    /// Identifica archivos y carpetas dentro de Assets/ que NO están referenciados por las escenas activas,
    /// prefabs protegidos, configuración URP/GraphicsSettings, scripts, audio ni Resources/StreamingAssets.
    /// Compatible con Unity 6 (6000.6.7f1) y URP.
    /// </summary>
    public static class UnusedAssetsAuditor
    {
        public class FolderAuditRow
        {
            public string TopFolder;
            public long TotalBytes;
            public long UsedBytes;
            public long UnusedBytes;
            public int TotalFiles;
            public int UsedFiles;
            public int UnusedFiles;
            public List<string> TopUnusedExamples = new List<string>();
        }

        public class AuditReport
        {
            public List<string> ProtectedScenePaths = new List<string>();
            public List<FolderAuditRow> Folders = new List<FolderAuditRow>();
            public List<string> UnusedAssetPaths = new List<string>();
            public long GrandTotalBytes;
            public long GrandUsedBytes;
            public long GrandUnusedBytes;
        }

        private static readonly string[] ProtectedSceneNames =
        {
            "SampleScene",
            "Nivel_01_Cabana",
            "Nivel_PruebaCamara",
            "Nivel_03_Tuneles",
            "Nivel_04_Celdas",
            "Nivel_05_Escape",
            "Configuracion",
            "Creditos"
        };

        private static readonly string[] ProtectedFolderPrefixes =
        {
            "Assets/Editor/",
            "Assets/Scripts/",
            "Assets/Settings/",
            "Assets/Prefabs/Core/",
            "Assets/Prefabs/Enemies/",
            "Assets/Prefabs/NPCs/",
            "Assets/Prefabs/Props/",
            "Assets/Audio/",
            "Assets/Sonido/"
        };

        [MenuItem("Tools/Cycle's Hell/Auditar Assets Sin Usar")]
        public static void RunAuditMenu()
        {
            AuditReport report = RunAudit();
            Debug.Log(FormatReport(report));
        }

        private static readonly HashSet<string> CompoundDependencyExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".unity", ".prefab", ".mat", ".asset", ".controller", ".overrideController",
            ".playable", ".mixer", ".lighting", ".terrainlayer", ".spriteatlas", ".spriteatlasv2",
            ".shadergraph", ".shadersubgraph", ".vfx", ".guiskin", ".fontsettings", ".physicMaterial", ".physicsMaterial"
        };

        /// <summary>
        /// Ejecuta una auditoría 100% de solo lectura (NO borra ni modifica ningún archivo).
        /// </summary>
        public static AuditReport RunAudit()
        {
            var report = new AuditReport();
            var protectedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var dependencyRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Todas las escenas habilitadas en EditorBuildSettings
            foreach (var s in EditorBuildSettings.scenes)
            {
                if (s != null && s.enabled && !string.IsNullOrEmpty(s.path) && File.Exists(s.path))
                {
                    string norm = NormalizePath(s.path);
                    protectedSet.Add(norm);
                    dependencyRoots.Add(norm);
                    if (!report.ProtectedScenePaths.Contains(norm))
                        report.ProtectedScenePaths.Add(norm);
                }
            }

            // Asegurar también las 8 escenas clave por nombre aunque alguna no esté marcada en BuildSettings
            foreach (string sceneName in ProtectedSceneNames)
            {
                string candidate = $"Assets/Scenes/{sceneName}.unity";
                if (File.Exists(candidate))
                {
                    string norm = NormalizePath(candidate);
                    protectedSet.Add(norm);
                    dependencyRoots.Add(norm);
                    if (!report.ProtectedScenePaths.Contains(norm))
                        report.ProtectedScenePaths.Add(norm);
                }
            }

            // 2. RenderPipelineAssets & Graphics/Quality Settings (URP, VolumeProfiles, etc.)
            AddObjectAssetPath(GraphicsSettings.defaultRenderPipeline, protectedSet, dependencyRoots);
            int qualityCount = QualitySettings.names.Length;
            for (int q = 0; q < qualityCount; q++)
            {
                AddObjectAssetPath(QualitySettings.GetRenderPipelineAssetAt(q), protectedSet, dependencyRoots);
            }

            // Proteger cualquier UniversalRenderPipelineAsset / VolumeProfile en Assets/Settings
            if (Directory.Exists("Assets/Settings"))
            {
                foreach (string guid in AssetDatabase.FindAssets("t:RenderPipelineAsset t:VolumeProfile", new[] { "Assets/Settings" }))
                {
                    string p = NormalizePath(AssetDatabase.GUIDToAssetPath(guid));
                    if (!string.IsNullOrEmpty(p))
                    {
                        protectedSet.Add(p);
                        dependencyRoots.Add(p);
                    }
                }
            }

            // 3. Escanear todos los archivos reales dentro de Assets/ (excluyendo .meta)
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string assetsAbs = Application.dataPath;
            string[] allFilesAbs = Directory.GetFiles(assetsAbs, "*", SearchOption.AllDirectories);

            var allAssetPaths = new List<string>(allFilesAbs.Length);
            foreach (string abs in allFilesAbs)
            {
                if (abs.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                string rel = NormalizePath("Assets" + abs.Substring(assetsAbs.Length));
                allAssetPaths.Add(rel);

                if (IsDirectlyProtectedRoot(rel))
                {
                    protectedSet.Add(rel);
                    string ext = Path.GetExtension(rel);
                    if (CompoundDependencyExtensions.Contains(ext))
                    {
                        dependencyRoots.Add(rel);
                    }
                }
            }

            // 4. Expandir dependencias recursivas reales SOLO sobre raíces compuestas (rápido y 100% exacto)
            string[] rootArray = dependencyRoots.ToArray();
            if (rootArray.Length > 0)
            {
                string[] deps = AssetDatabase.GetDependencies(rootArray, true);
                foreach (string d in deps)
                {
                    if (!string.IsNullOrEmpty(d))
                    {
                        protectedSet.Add(NormalizePath(d));
                    }
                }
            }

            // 5. Clasificar y sumar tamaños reales en disco por carpeta de primer nivel
            var folderMap = new Dictionary<string, FolderAuditRow>(StringComparer.OrdinalIgnoreCase);
            var unusedByFolder = new Dictionary<string, List<(string path, long bytes)>>(StringComparer.OrdinalIgnoreCase);

            foreach (string relPath in allAssetPaths)
            {
                string fullPath = Path.Combine(projectRoot, relPath);
                long fileBytes = 0;
                if (File.Exists(fullPath))
                {
                    fileBytes = new FileInfo(fullPath).Length;
                }

                string topFolder = GetTopLevelFolder(relPath);
                if (!folderMap.TryGetValue(topFolder, out FolderAuditRow row))
                {
                    row = new FolderAuditRow { TopFolder = topFolder };
                    folderMap[topFolder] = row;
                    unusedByFolder[topFolder] = new List<(string, long)>();
                }

                bool isUsed = protectedSet.Contains(relPath);
                row.TotalFiles++;
                row.TotalBytes += fileBytes;
                report.GrandTotalBytes += fileBytes;

                if (isUsed)
                {
                    row.UsedFiles++;
                    row.UsedBytes += fileBytes;
                    report.GrandUsedBytes += fileBytes;
                }
                else
                {
                    row.UnusedFiles++;
                    row.UnusedBytes += fileBytes;
                    report.GrandUnusedBytes += fileBytes;
                    report.UnusedAssetPaths.Add(relPath);
                    unusedByFolder[topFolder].Add((relPath, fileBytes));
                }
            }

            // Agregar ejemplos de los archivos/subcarpetas sin usar más pesados por carpeta
            foreach (var kv in folderMap)
            {
                var list = unusedByFolder[kv.Key];
                var topSub = list
                    .GroupBy(item => GetSecondLevelLabel(item.path))
                    .Select(g => (label: g.Key, bytes: g.Sum(x => x.bytes), count: g.Count()))
                    .OrderByDescending(x => x.bytes)
                    .Take(3);

                foreach (var sub in topSub)
                {
                    kv.Value.TopUnusedExamples.Add($"{sub.label} ({BytesToMB(sub.bytes):F1} MB, {sub.count} arch.)");
                }
            }

            report.Folders = folderMap.Values
                .OrderByDescending(r => r.UnusedBytes)
                .ThenByDescending(r => r.TotalBytes)
                .ToList();

            return report;
        }

        /// <summary>
        /// Método seguro de limpieza. SOLO debe invocarse tras autorización explícita del usuario.
        /// Borra archivos no usados mediante AssetDatabase.DeleteAssets y elimina carpetas vacías únicamente dentro de las rutas objetivo.
        /// </summary>
        /// <param name="dryRun">Si es true, no borra nada y solo reporta lo que borraría.</param>
        /// <param name="onlyTopFolders">Opcional: restringir limpieza únicamente a ciertas carpetas de primer nivel (ej. "Assets/FantasyEnvironments").</param>
        public static string CleanUnusedAssets(bool dryRun = true, string[] onlyTopFolders = null)
        {
            AuditReport report = RunAudit();
            HashSet<string> filterSet = null;
            if (onlyTopFolders != null && onlyTopFolders.Length > 0)
            {
                filterSet = new HashSet<string>(onlyTopFolders.Select(NormalizePath), StringComparer.OrdinalIgnoreCase);
            }

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            long bytesBefore = MeasureAssetsBytes(Application.dataPath);

            var targets = new List<string>();
            long targetBytes = 0;
            int skippedUserRootScenes = 0;

            foreach (string path in report.UnusedAssetPaths)
            {
                string norm = NormalizePath(path);
                string top = GetTopLevelFolder(norm);
                if (filterSet != null && !filterSet.Contains(top))
                    continue;

                // Seguridad extra: nunca borrar escenas .unity raíz en Assets/Scenes/ (sí borra demos en Assets/Scenes/ZNS3D/)
                string[] parts = norm.Split('/');
                if (parts.Length == 3 && top.Equals("Assets/Scenes", StringComparison.OrdinalIgnoreCase) && norm.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                {
                    skippedUserRootScenes++;
                    continue;
                }

                targets.Add(norm);
                string full = Path.Combine(projectRoot, norm);
                if (File.Exists(full)) targetBytes += new FileInfo(full).Length;
            }

            if (dryRun)
            {
                return $"[DRY RUN] Se borrarían {targets.Count} archivos no usados ({BytesToMB(targetBytes):F2} MB). No se eliminó ningún archivo.";
            }

            var failedPaths = new List<string>();
            AssetDatabase.DeleteAssets(targets.ToArray(), failedPaths);
            int deleted = targets.Count - failedPaths.Count;

            // Eliminar carpetas vacías ÚNICAMENTE dentro de las carpetas objetivo (o en todo Assets/ si no hubo filtro)
            int emptyDirsRemoved = 0;
            if (filterSet != null)
            {
                foreach (string relDir in filterSet)
                {
                    string absDir = Path.Combine(projectRoot, relDir);
                    if (Directory.Exists(absDir))
                    {
                        emptyDirsRemoved += DeleteEmptyDirectoriesRecursive(absDir);
                    }
                }
            }
            else
            {
                emptyDirsRemoved = DeleteEmptyDirectoriesRecursive(Application.dataPath);
            }

            AssetDatabase.Refresh();
            long bytesAfter = MeasureAssetsBytes(Application.dataPath);
            long freedBytes = bytesBefore - bytesAfter;

            return $"Limpieza completada: {deleted} archivos eliminados ({failedPaths.Count} fallidos, {skippedUserRootScenes} escenas raíz conservadas), " +
                   $"{emptyDirsRemoved} carpetas vacías eliminadas. " +
                   $"Antes: {BytesToMB(bytesBefore):N2} MB ({bytesBefore / (1024d * 1024d * 1024d):N2} GB) -> " +
                   $"Después: {BytesToMB(bytesAfter):N2} MB ({bytesAfter / (1024d * 1024d * 1024d):N2} GB) | " +
                   $"Liberado: {BytesToMB(freedBytes):N2} MB ({freedBytes / (1024d * 1024d * 1024d):N2} GB).";
        }

        private static long MeasureAssetsBytes(string assetsAbs)
        {
            long sum = 0;
            foreach (string f in Directory.GetFiles(assetsAbs, "*", SearchOption.AllDirectories))
            {
                if (f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                sum += new FileInfo(f).Length;
            }
            return sum;
        }

        public static string FormatReport(AuditReport report)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== AUDITORÍA SEGURA DE ASSETS SIN USAR — CYCLE'S HELL ===");
            sb.AppendLine($"Escenas protegidas ({report.ProtectedScenePaths.Count}): {string.Join(", ", report.ProtectedScenePaths)}");
            sb.AppendLine($"TOTAL Assets/: {BytesToMB(report.GrandTotalBytes):F2} MB ({report.GrandTotalBytes / (1024d * 1024d * 1024d):F2} GB)");
            sb.AppendLine($"EN USO (protegido): {BytesToMB(report.GrandUsedBytes):F2} MB");
            sb.AppendLine($"SIN USAR (ahorro potencial): {BytesToMB(report.GrandUnusedBytes):F2} MB ({report.GrandUnusedBytes / (1024d * 1024d * 1024d):F2} GB) en {report.UnusedAssetPaths.Count} archivos");
            sb.AppendLine();
            sb.AppendLine("Carpeta | Total MB | En Uso MB | Sin Usar MB | Arch. Sin Usar | Principales candidatos sin usar");
            foreach (var r in report.Folders)
            {
                string ex = r.TopUnusedExamples.Count > 0 ? string.Join("; ", r.TopUnusedExamples) : "-";
                sb.AppendLine($"{r.TopFolder} | {BytesToMB(r.TotalBytes):F2} | {BytesToMB(r.UsedBytes):F2} | {BytesToMB(r.UnusedBytes):F2} | {r.UnusedFiles}/{r.TotalFiles} | {ex}");
            }
            return sb.ToString();
        }

        private static bool IsDirectlyProtectedRoot(string relPath)
        {
            if (relPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ||
                relPath.EndsWith(".asmdef", StringComparison.OrdinalIgnoreCase) ||
                relPath.EndsWith(".asmref", StringComparison.OrdinalIgnoreCase) ||
                relPath.EndsWith(".inputactions", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            foreach (string prefix in ProtectedFolderPrefixes)
            {
                if (relPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            // Cualquier archivo dentro de carpetas llamadas Resources o StreamingAssets
            string lower = relPath.ToLowerInvariant();
            if (lower.Contains("/resources/") || lower.Contains("/streamingassets/"))
            {
                return true;
            }

            return false;
        }

        private static void AddObjectAssetPath(UnityEngine.Object obj, HashSet<string> protectedSet, HashSet<string> depRoots)
        {
            if (obj == null) return;
            string p = AssetDatabase.GetAssetPath(obj);
            if (!string.IsNullOrEmpty(p))
            {
                string norm = NormalizePath(p);
                protectedSet.Add(norm);
                depRoots.Add(norm);
            }
        }

        private static string GetTopLevelFolder(string relPath)
        {
            string[] parts = relPath.Split('/');
            if (parts.Length >= 3) return $"{parts[0]}/{parts[1]}";
            return "Assets (Raíz)";
        }

        private static string GetSecondLevelLabel(string relPath)
        {
            string[] parts = relPath.Split('/');
            if (parts.Length >= 4) return $"{parts[2]}/{parts[3]}";
            if (parts.Length == 3) return parts[2];
            return relPath;
        }

        private static string NormalizePath(string path)
        {
            return path.Replace('\\', '/');
        }

        private static double BytesToMB(long bytes)
        {
            return bytes / (1024d * 1024d);
        }

        private static int DeleteEmptyDirectoriesRecursive(string dir)
        {
            int removed = 0;
            foreach (string sub in Directory.GetDirectories(dir))
            {
                removed += DeleteEmptyDirectoriesRecursive(sub);
            }

            if (string.Equals(dir, Application.dataPath, StringComparison.OrdinalIgnoreCase))
                return removed;

            bool hasFiles = Directory.GetFiles(dir).Any(f => !f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase));
            bool hasDirs = Directory.GetDirectories(dir).Length > 0;
            if (!hasFiles && !hasDirs)
            {
                string rel = NormalizePath("Assets" + dir.Substring(Application.dataPath.Length));
                if (AssetDatabase.DeleteAsset(rel))
                {
                    removed++;
                }
            }
            return removed;
        }
    }
}
