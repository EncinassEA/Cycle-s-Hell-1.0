using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using CyclesHell.Audio;
using CyclesHell.Gameplay;
using CyclesHell.UI;

namespace CyclesHell.EditorTools
{
    /// <summary>
    /// Herramienta de Editor "Tools/Cycle's Hell/Vincular Audios Personalizados":
    /// Escanea Assets/Audio y Assets/Sonido y asigna automáticamente:
    /// - "persecucion" -> DynamicHorrorAudio.chaseMusicClip & FinalEscapeCutscene.chaseMusicClip
    /// - "grito" / "gritos" / "grito1..3" -> DynamicHorrorAudio.screamClips[], CreepySoundDirector.distantScreamClips[], FinalEscapeCutscene.screamClip
    /// - "final" -> DynamicHorrorAudio.finaleCreditsClip, FinalEscapeCutscene.finaleCreditsClip, StarWarsCreditsController.creditsMusicClip
    /// </summary>
    public static class CustomAudioLinkerTool
    {
        [MenuItem("Tools/Cycle's Hell/Vincular Audios Personalizados")]
        public static void LinkAllCustomAudiosMenu()
        {
            string report = LinkAllCustomAudios();
            Debug.Log(report);
        }

        public static string LinkAllCustomAudios()
        {
            AudioClip chaseClip = null;
            AudioClip finalClip = null;
            List<AudioClip> screamClips = new List<AudioClip>();

            string[] searchFolders = GetExistingFolders("Assets/Audio", "Assets/Sonido");
            if (searchFolders.Length == 0) searchFolders = new[] { "Assets" };

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", searchFolders);
            foreach (string g in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                string fileName = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) continue;

                if (chaseClip == null && fileName.Contains("persecucion"))
                {
                    chaseClip = clip;
                }
                else if (fileName.Contains("grito"))
                {
                    screamClips.Add(clip);
                }
                else if (finalClip == null && fileName.Contains("final"))
                {
                    finalClip = clip;
                }
            }

            // Orden estable de gritos por nombre
            screamClips.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));

            // 1. Vincular en Audio_Core.prefab (se propaga a los 5 niveles)
            string audioCorePath = "Assets/Prefabs/Core/Audio_Core.prefab";
            GameObject audioCore = PrefabUtility.LoadPrefabContents(audioCorePath);
            if (audioCore != null)
            {
                DynamicHorrorAudio dyn = audioCore.GetComponent<DynamicHorrorAudio>();
                if (dyn == null) dyn = audioCore.AddComponent<DynamicHorrorAudio>();
                dyn.chaseMusicClip = chaseClip;
                dyn.screamClips = screamClips.ToArray();
                dyn.finaleCreditsClip = finalClip;
                EditorUtility.SetDirty(dyn);
                PrefabUtility.SaveAsPrefabAsset(audioCore, audioCorePath);
                PrefabUtility.UnloadPrefabContents(audioCore);
            }

            // Guardar escena actual para restaurar al final
            string activeScenePath = EditorSceneManager.GetActiveScene().path;

            // 2. Vincular en Creditos.unity
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Creditos.unity") != null)
            {
                var sc = EditorSceneManager.OpenScene("Assets/Scenes/Creditos.unity", OpenSceneMode.Single);
                var credits = UnityEngine.Object.FindAnyObjectByType<StarWarsCreditsController>();
                if (credits != null && finalClip != null)
                {
                    credits.creditsMusicClip = finalClip;
                    SerializedObject so = new SerializedObject(credits);
                    var volProp = so.FindProperty("musicVolume");
                    if (volProp != null) volProp.floatValue = 0.72f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(credits);
                    EditorSceneManager.MarkSceneDirty(sc);
                    EditorSceneManager.SaveScene(sc);
                }
            }

            // 3. Vincular en Nivel_05_Escape.unity (FinalEscapeCutscene + CreepySoundDirector) y en los demás niveles (CreepySoundDirector)
            string[] levelScenes = {
                "Assets/Scenes/Nivel_01_Cabana.unity",
                "Assets/Scenes/Nivel_PruebaCamara.unity",
                "Assets/Scenes/Nivel_03_Tuneles.unity",
                "Assets/Scenes/Nivel_04_Celdas.unity",
                "Assets/Scenes/Nivel_05_Escape.unity"
            };

            foreach (string scenePath in levelScenes)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null) continue;
                var sc = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                bool dirty = false;

                var directors = UnityEngine.Object.FindObjectsByType<CreepySoundDirector>(FindObjectsInactive.Include);
                foreach (var dir in directors)
                {
                    if (dir != null && screamClips.Count > 0)
                    {
                        dir.distantScreamClips = screamClips.ToArray();
                        EditorUtility.SetDirty(dir);
                        dirty = true;
                    }
                }

                var escapeCutscene = UnityEngine.Object.FindAnyObjectByType<FinalEscapeCutscene>();
                if (escapeCutscene != null)
                {
                    escapeCutscene.chaseMusicClip = chaseClip;
                    escapeCutscene.screamClip = screamClips.Count > 0 ? screamClips[0] : null;
                    escapeCutscene.finaleCreditsClip = finalClip;
                    EditorUtility.SetDirty(escapeCutscene);
                    dirty = true;
                }

                // Asegurar DynamicHorrorAudio también si Audio_Core no fuera prefab-linked en alguna escena
                var audioMgrs = UnityEngine.Object.FindObjectsByType<HorrorAudioManager>(FindObjectsInactive.Include);
                foreach (var mgr in audioMgrs)
                {
                    if (mgr != null)
                    {
                        var dyn = mgr.GetComponent<DynamicHorrorAudio>();
                        if (dyn == null)
                        {
                            dyn = mgr.gameObject.AddComponent<DynamicHorrorAudio>();
                            dirty = true;
                        }
                        if (dyn.chaseMusicClip != chaseClip || dyn.finaleCreditsClip != finalClip ||
                            (dyn.screamClips == null || dyn.screamClips.Length != screamClips.Count))
                        {
                            dyn.chaseMusicClip = chaseClip;
                            dyn.screamClips = screamClips.ToArray();
                            dyn.finaleCreditsClip = finalClip;
                            EditorUtility.SetDirty(dyn);
                            dirty = true;
                        }
                    }
                }

                if (dirty)
                {
                    EditorSceneManager.MarkSceneDirty(sc);
                    EditorSceneManager.SaveScene(sc);
                }
            }

            if (!string.IsNullOrEmpty(activeScenePath) && AssetDatabase.LoadAssetAtPath<SceneAsset>(activeScenePath) != null)
            {
                EditorSceneManager.OpenScene(activeScenePath, OpenSceneMode.Single);
            }

            AssetDatabase.SaveAssets();

            string screamNames = screamClips.Count > 0
                ? string.Join(", ", screamClips.ConvertAll(c => c.name))
                : "(ninguno - respaldo procedural)";

            return $"[CustomAudioLinkerTool] Vinculación completada:\n" +
                   $"  - chaseMusicClip: {(chaseClip != null ? chaseClip.name : "(respaldo procedural)")}\n" +
                   $"  - screamClips[{screamClips.Count}]: {screamNames}\n" +
                   $"  - finaleCreditsClip: {(finalClip != null ? finalClip.name : "(respaldo procedural)")}";
        }

        private static string[] GetExistingFolders(params string[] paths)
        {
            List<string> list = new List<string>();
            foreach (string p in paths)
                if (AssetDatabase.IsValidFolder(p)) list.Add(p);
            return list.ToArray();
        }
    }
}
