#!/usr/bin/env python3
"""
Extract Unity assets from Elements Epic Heroes Steam game using UnityPy
"""

import UnityPy
import os
import shutil
from pathlib import Path

GAME_DIR = Path("D:/Downloads/Elements Epic Heroes - Steam Copy")
DATA_DIR = GAME_DIR / "epic_Data"
OUTPUT_DIR = GAME_DIR / "eeh-unity" / "Assets"
ASSETS_DIR = DATA_DIR

# UnityPy class IDs we care about
IMPORTANT_TYPES = {
    'Texture2D', 'Sprite', 'Mesh', 'Material', 'Shader', 'TextAsset',
    'AudioClip', 'AnimationClip', 'AnimatorController', 'AnimatorOverrideController',
    'GameObject', 'Transform', 'MeshRenderer', 'SkinnedMeshRenderer',
    'MonoBehaviour', 'ScriptableObject', 'Prefab', 'Scene',
    'Font', 'TextMesh', 'UI.Text', 'UI.Image', 'UI.RawImage',
    'ParticleSystem', 'TerrainData', 'Terrain', 'LightmapData',
    'RenderTexture', 'Cubemap', 'MovieTexture', 'VideoClip',
    'AudioMixer', 'AudioMixerGroup', 'AudioMixerSnapshot',
    'PhysicsMaterial', 'PhysicsMaterial2D', 'PhysicMaterial',
    'Animation', 'Avatar', 'RuntimeAnimatorController',
    'NavMeshData', 'Tilemap', 'Tile', 'TilemapRenderer',
    'SpriteAtlas', 'SpriteAtlasTexture', 'RenderPipelineAsset',
    'VisualEffect', 'VisualEffectAsset', 'ShaderGraph',
    'ComputeShader', 'RayTracingShader', 'ShaderVariantCollection'
}

def extract_asset(obj, output_path):
    """Extract a UnityPy object to file"""
    try:
        if obj.type.name in ['Texture2D', 'Sprite']:
            data = obj.read()
            if data.m_Width > 0 and data.m_Height > 0:
                img = data.image
                if img:
                    img.save(output_path.with_suffix('.png'))
                    return True
        elif obj.type.name == 'TextAsset':
            data = obj.read()
            output_path.write_bytes(data.m_Script.encode('utf-8') if isinstance(data.m_Script, str) else data.m_Script)
            return True
        elif obj.type.name == 'AudioClip':
            data = obj.read()
            samples = data.samples
            if samples:
                for name, sample in samples.items():
                    out_path = output_path.parent / f"{output_path.stem}_{name}.wav"
                    with open(out_path, 'wb') as f:
                        f.write(sample)
                return True
        elif obj.type.name == 'Mesh':
            data = obj.read()
            # Export as OBJ
            obj_data = data.export()
            output_path.with_suffix('.obj').write_text(obj_data)
            return True
        elif obj.type.name == 'Shader':
            data = obj.read()
            output_path.with_suffix('.shader').write_text(data.export())
            return True
        elif obj.type.name == 'Material':
            data = obj.read()
            # Export material properties
            mat_data = data.export()
            output_path.with_suffix('.mat').write_text(mat_data)
            return True
        elif obj.type.name == 'MonoBehaviour':
            data = obj.read()
            if data.m_Script:
                script = data.m_Script.read()
                if script:
                    script_name = getattr(script, 'm_Name', 'UnknownScript')
                    output_path.parent.mkdir(parents=True, exist_ok=True)
                    (output_path.parent / f"{script_name}.cs").write_text("// Decompiled MonoBehaviour\n// Original script: " + script_name)
                    return True
        elif obj.type.name == 'GameObject':
            data = obj.read()
            # Export GameObject hierarchy
            go_data = data.export()
            output_path.with_suffix('.prefab').write_text(go_data)
            return True
        elif obj.type.name in ['AnimatorController', 'AnimatorOverrideController']:
            data = obj.read()
            output_path.with_suffix('.controller').write_text(data.export())
            return True
        elif obj.type.name == 'AnimationClip':
            data = obj.read()
            output_path.with_suffix('.anim').write_text(data.export())
            return True
        elif obj.type.name == 'Font':
            data = obj.read()
            if data.m_FontData:
                output_path.with_suffix('.ttf').write_bytes(data.m_FontData)
                return True
        elif obj.type.name == 'SpriteAtlas':
            data = obj.read()
            # Export atlas data
            output_path.with_suffix('.json').write_text(data.export())
            return True
    except Exception as e:
        pass
    return False

def extract_all_assets():
    """Extract all assets from the game data"""
    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
    
    # Create standard Unity folder structure
    folders = [
        'Assets/Scenes', 'Assets/Prefabs', 'Assets/Materials',
        'Assets/Textures', 'Assets/Sprites', 'Assets/Meshes',
        'Assets/Shaders', 'Assets/Scripts', 'Assets/Audio',
        'Assets/Animations', 'Assets/Fonts', 'Assets/Resources',
        'Assets/StreamingAssets', 'Assets/Plugins', 'Assets/Editor',
        'Assets/Scenes/Levels', 'Assets/Prefabs/Characters',
        'Assets/Prefabs/Props', 'Assets/Prefabs/UI',
        'Assets/Textures/UI', 'Assets/Textures/Characters',
        'Assets/Textures/Environment', 'Assets/Textures/Effects',
        'Assets/Audio/Music', 'Assets/Audio/SFX', 'Assets/Audio/Voice',
        'Assets/Animations/Characters', 'Assets/Animations/UI',
        'Assets/Scripts/Gameplay', 'Assets/Scripts/UI',
        'Assets/Scripts/Systems', 'Assets/Shaders/Custom',
        'Assets/Resources/Prefabs', 'Assets/Resources/Textures',
        'Assets/Resources/Audio', 'Assets/Resources/Data',
    ]
    for folder in folders:
        (OUTPUT_DIR / folder).mkdir(parents=True, exist_ok=True)
    
    # Find all .assets files and resource files
    asset_files = list(ASSETS_DIR.glob("*.assets")) + \
                  list(ASSETS_DIR.glob("*.resS")) + \
                  list(ASSETS_DIR.glob("*.resource")) + \
                  list(ASSETS_DIR.glob("sharedassets*.assets")) + \
                  list(ASSETS_DIR.glob("level*.assets")) + \
                  list((ASSETS_DIR / "StreamingAssets").glob("*.assets")) + \
                  list((ASSETS_DIR / "StreamingAssets").glob("*.resS"))
    
    print(f"Found {len(asset_files)} asset files to process")
    
    extracted_counts = {t: 0 for t in IMPORTANT_TYPES}
    
    for asset_file in asset_files:
        print(f"Processing {asset_file.name}...")
        try:
            env = UnityPy.load(str(asset_file))
            
            for obj in env.objects:
                if obj.type.name in IMPORTANT_TYPES:
                    try:
                        data = obj.read()
                        
                        # Determine output path based on type
                        type_name = obj.type.name
                        name = getattr(data, 'm_Name', f'{type_name}_{obj.path_id}')
                        if not name or name == '':
                            name = f'{type_name}_{obj.path_id}'
                        
                        # Sanitize name
                        safe_name = "".join(c for c in name if c.isalnum() or c in '._- ').strip()
                        
                        if type_name in ['Texture2D', 'Sprite']:
                            out_path = OUTPUT_DIR / 'Textures' / safe_name
                        elif type_name == 'Mesh':
                            out_path = OUTPUT_DIR / 'Meshes' / safe_name
                        elif type_name == 'Material':
                            out_path = OUTPUT_DIR / 'Materials' / safe_name
                        elif type_name == 'Shader':
                            out_path = OUTPUT_DIR / 'Shaders' / safe_name
                        elif type_name == 'TextAsset':
                            out_path = OUTPUT_DIR / 'Resources' / 'Data' / safe_name
                        elif type_name == 'AudioClip':
                            out_path = OUTPUT_DIR / 'Audio' / 'SFX' / safe_name
                        elif type_name == 'AnimationClip':
                            out_path = OUTPUT_DIR / 'Animations' / safe_name
                        elif type_name == 'AnimatorController':
                            out_path = OUTPUT_DIR / 'Animations' / safe_name
                        elif type_name == 'Font':
                            out_path = OUTPUT_DIR / 'Fonts' / safe_name
                        elif type_name == 'MonoBehaviour':
                            out_path = OUTPUT_DIR / 'Scripts' / safe_name
                        elif type_name == 'GameObject':
                            out_path = OUTPUT_DIR / 'Prefabs' / safe_name
                        elif type_name == 'SpriteAtlas':
                            out_path = OUTPUT_DIR / 'Sprites' / 'Atlases' / safe_name
                        else:
                            out_path = OUTPUT_DIR / 'Resources' / type_name / safe_name
                        
                        out_path.parent.mkdir(parents=True, exist_ok=True)
                        
                        if extract_asset(obj, out_path):
                            extracted_counts[type_name] = extracted_counts.get(type_name, 0) + 1
                    except Exception as e:
                        pass
        except Exception as e:
            print(f"  Error loading {asset_file.name}: {e}")
    
    print("\nExtraction summary:")
    for t, count in extracted_counts.items():
        if count > 0:
            print(f"  {type_name}: {count}")

    # Also extract StreamingAssets
    streaming_src = DATA_DIR / "StreamingAssets"
    streaming_dst = OUTPUT_DIR / "StreamingAssets"
    if streaming_src.exists():
        shutil.copytree(streaming_src, streaming_dst, dirs_exist_ok=True)
        print(f"\nCopied StreamingAssets to {streaming_dst}")
    
    # Extract managed assemblies (C# scripts)
    managed_src = DATA_DIR / "Managed"
    scripts_dst = OUTPUT_DIR / "Scripts" / "Assemblies"
    scripts_dst.mkdir(parents=True, exist_ok=True)
    for dll in managed_src.glob("*.dll"):
        if not dll.name.startswith(('System', 'Mono.', 'UnityEngine', 'mscorlib', 'Photon', 'PlayMaker', 'Flurry', 'P31RestKit', 'Zadzen')):
            shutil.copy2(dll, scripts_dst / dll.name)
            print(f"Copied assembly: {dll.name}")

if __name__ == "__main__":
    extract_all_assets()
    print("\nExtraction complete!")
    print(f"Output directory: {OUTPUT_DIR}")