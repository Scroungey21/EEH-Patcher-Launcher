# Unity mod workspace

Add this folder from Unity Hub and open it in Unity 6000.5.8f1. In the Project tab, open `Assets/Scenes/ModPreview.unity` and press Play. The sample cube rotates and gives you a scene for previewing your own materials and edits.

`Assets/Extracted` contains assets read from your local Windows installation, grouped by asset type and source file. `eeh-asset-index.json` maps each project-relative path back to its source file and object ID. Its hashes describe the extracted bytes before you edit them. Keep the corresponding `.meta` files when moving assets. Use the Editor to move or rename them and preserve references.

Keep mod scripts and scenes in your own folders under `Assets`. The original game's code, scenes, and authoring settings are outside this workspace. The preview scene uses an independently created material and C# component.
