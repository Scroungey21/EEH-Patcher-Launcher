# Unity mod workspace

Add this folder from Unity Hub and open it in Unity 6000.5.8f1. In the Project tab, open `Assets/Scenes/ModPreview.unity` and press Play. The sample cube rotates and gives you a scene for previewing your own materials and edits.

`Assets/Extracted` contains assets from the local installation or Android package you selected, grouped by asset type and source file. `eeh-asset-index.json` maps each project-relative path back to its source container and object ID. Its hashes describe the extracted bytes before you edit them. Keep the corresponding `.meta` files when moving assets. Use the Editor to move or rename them and preserve references.

Keep mod scripts and scenes in your own folders under `Assets`. The original game's code, scenes, and authoring settings are outside this workspace. The preview scene uses an independently created material and C# component.

For an Android texture mod, save the edited PNG at the same indexed path and pixel dimensions. In the launcher, open **Export offline APK** for the matching imported build and choose this folder under **Edited Unity workspace**. The export applies supported uncompressed, ETC RGB, and PowerVR texture edits, includes the expansion, and signs a new APK with your key. Compressed edits are lossy. PowerVR interpolation can affect nearby texels, and RGB formats store no alpha. Leave the workspace field empty to build with the original textures.
