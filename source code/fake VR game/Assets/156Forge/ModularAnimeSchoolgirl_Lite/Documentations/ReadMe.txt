================================================================================
 Modular Anime Schoolgirl - Lite Edition (Free Starter Pack)
 ReadMe / Documentation
================================================================================

Thank you for downloading "Modular Anime Schoolgirl - Lite Edition"!
I hope this asset helps with your projects.

================================================================================
 1. OVERVIEW
================================================================================
This is a free Lite Edition starter pack featuring a low-poly, modular 3D anime high school girl (in a Japanese school uniform), designed specifically for social, mobile, and casual game projects.

This pack includes 1 stylized base character, modular hairstyle and outfit parts, simple accessories, prefabs, materials, textures, demo scenes, and a custom Toon & Outline Shader compatible with both the Built-in Render Pipeline and URP.


================================================================================
 2. COMPATIBILITY
================================================================================
[Tested Unity Versions]
- Unity 2022.3.22f1 LTS
- Unity 6 (6000.0.4f1)

[Supported Render Pipelines]
- Built-in Render Pipeline
- Universal Render Pipeline (URP)


================================================================================
 3. PACKAGE CONTENTS
================================================================================
- Modular Base Character (Body) x 1
- Hair Parts x 2
- Upper Body Parts (Outfits) x 2
- Accessories (Ahoge / Cowlick, Glasses, Socks, Shoes)
- Custom Toon & Outline Shader (Built-in & URP)
- Pre-configured Materials & Textures
- Demo Scenes (Built-in & URP)
- Ready-to-use Character & Part Prefabs

Check out the included demo scene to see examples of how modular parts can be combined.
* Demo Scene Path: Assets/156Forge/ModularAnimeSchoolgirl_Lite/DemoScene/


================================================================================
 4. QUICK SETUP GUIDE
================================================================================
1. Import this package into your Unity project (Built-in or URP).
2. Open your scene.
3. Navigate to the "Prefabs" folder and drag & drop the appropriate prefab (URP or BuiltIn) into your Scene / Hierarchy.
* NOTE: Please use the provided Prefabs instead of editing the raw FBX model files directly.


================================================================================
 5. CHARACTER CUSTOMIZATION
================================================================================
[In the Editor]
1. Expand the character prefab in the Hierarchy.
2. Select the parts you DO NOT want to use, and uncheck "Active" in the Inspector.
3. Select the parts you WANT to use, and check "Active" in the Inspector.

[Via Script (C#)]
You can easily toggle parts via code:
- Show: targetPart.SetActive(true);
- Hide: targetPart.SetActive(false);
* Note: Replace "targetPart" with a reference to the specific child part GameObject (do not disable the root character GameObject).


================================================================================
 6. MATERIAL SETUP & CUSTOMIZATION
================================================================================
[How to Apply Materials]
1. Open the "Materials" folder (URP or BuiltIn, depending on your project).
   - "Colors": Universal color materials applicable to any part.
   - "UpperBodys": Dedicated materials for tops (includes textures).
   - "Hairs": Dedicated materials for hair (includes "Angel Ring" highlight settings).
2. Drag & drop the material directly onto the corresponding character part in the Scene.

[How to Customize Materials]
1. We strongly recommend duplicating an existing material before modifying it.
2. Select the duplicated material and adjust the parameters in the Inspector.
   * Tip: Most textures have transparent backgrounds, allowing you to change 
     the "Main Color" freely. (Some details, like buttons, have fixed texture colors).

--------------------------------------------------------------------------------
 Toon Shader Parameter Reference
--------------------------------------------------------------------------------
- Main Color: Base color of the material.
- Base (RGB): Texture map (Alpha channel blends with Main Color).
- Receive Cast Shadows: Toggles receiving shadows from other objects.
- Cast Shadow Bias: Depth adjustment to fix shadow noise/artifacts (URP only).
- Cast Shadow Edge Smoothness: Softness of cast shadow borders.
- 1st Shadow Color: Primary shadow color (HDR supported, Multiplied over base).
- 1st Shadow Threshold: Threshold/range for the primary shadow.
- 1st Shadow Smoothness: Border softness of the primary shadow.
- Use 2nd Shadow: Enables/disables secondary (deeper) shadow tier.
- 2nd Shadow Color: Secondary shadow color (HDR supported).
- 2nd Shadow Threshold: Threshold/range for the secondary shadow.
- 2nd Shadow Smoothness: Border softness of the secondary shadow.
- Use Highlight: Enables/disables specular highlight.
- Highlight Color: Highlight color (HDR supported).
- Highlight Threshold: Size/range of the highlight.
- Highlight Smoothness: Border softness of the highlight.
- Use Angel Ring: Enables/disables anime-style hair highlight (for hair only).
- Angel Ring Color: Color of the hair ring highlight (HDR supported).
- Angel Ring Position: Vertical position of the hair ring.
- Angel Ring Width: Width of the hair ring.
- Angel Ring Smoothness: Border softness of the hair ring.
- Outline Color: Outline border color.
- Outline Width: Thickness of the outline (Set to 0 to disable).


================================================================================
 7. CREATING PREFAB VARIANTS
================================================================================
Once you have finished customizing the costume parts and materials:
1. Drag the customized character from the Hierarchy back into the "Prefabs" folder.
2. When prompted, select "Prefab Variant".
This allows you to save and manage your custom character presets efficiently.


================================================================================
 8. HOW TO USE MIXAMO ANIMATIONS
================================================================================
1. Go to Mixamo (mixamo.com) and click [UPLOAD CHARACTER].
2. Upload the FBX file: "Schoolgirl_v1.0_Mixamo" (located in the Models folder).
3. Choose any animation on Mixamo.
4. Click [DOWNLOAD] with the following recommended settings:
   - Format: FBX for Unity (or FBX Binary)
   - Skin: Without Skin
   - Frames per Second: 30 (or 60)
   - Keyframe Reduction: None
5. Import the downloaded animation into Unity and set its Rig to "Humanoid".


================================================================================
 9. IMPORTANT NOTES / NOTICES
================================================================================
- No Animations Included: Animation/motion data is NOT included in this package. The model only includes a Humanoid-compatible skeleton/rig.
- Mesh Clipping: Depending on the combination of parts, you may need to hide (deactivate) certain parts to avoid mesh overlapping.
- Proportion-related Clipping: Due to the character's exaggerated, stylized proportions, mesh clipping (e.g., hands clipping into the head) may occur depending on certain animations or poses.


================================================================================
 CONTACT & SUPPORT
================================================================================
Publisher: 156Forge
If you have any questions, feedback, or bug reports, please feel free to reach out to us at:
156forge@gmail.com

================================================================================