# Anatomical source data for the practice athletes

The four fictional builds share a rig, topology and UVs. Their faces, muscle volume and overall proportions remain distinct. PlayerX adapts filtered geometry from a head scan and normalized measurements from an anatomical model. It does not ship the original meshes, faces, photographs, textures or biological data files. These changes do not constitute a full photogrammetric scan of an athlete. See the [credits bundled with the player and review archives](../Assets/PlayerX/Resources/Scan-LICENSE.txt). Tap **PLAYERX · i** or press F1 in practice for credits.

## Face and upper chest

[Infinite, 3D Head Scan by Lee Perry-Smith](https://github.com/keijiro/InfiniteScan/tree/150b6c46ebb6a011b93ed2e0fee9b612df78281b) is licensed under [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/). Morgan McGuire and Guedis Cardenas converted the data. Keijiro Takahashi adapted it for Unity. The original source is based on work at www.triplegangers.com.

PlayerX projects the front surface of the 8,844-point [head and bust](https://raw.githubusercontent.com/keijiro/InfiniteScan/150b6c46ebb6a011b93ed2e0fee9b612df78281b/Assets/InfiniteScan/Head.fbx). Subtracting two Gaussian-filtered depths removes the broad shape and fine noise. Average the two sides, register facial landmarks and remap the result to 97 × 35 face and 30 × 42 upper chest samples. At mesh construction the eye surfaces follow their surrounding tissue. The second grid adds relief near the collarbones through the shirt. Both have a smooth falloff. The inverse transpose of the local deformation adjusts the surface normal.

## Arm and leg contours

BodyParts3D, © The Database Center for Life Science licensed under CC Attribution 4.0 International

[Database licence](https://dbarchive.biosciencedbc.jp/en/bodyparts3d/lic.html) · [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) · [Methods](https://pmc.ncbi.nlm.nih.gov/articles/PMC2686534/)

The skin surface FMA7163 in BodyParts3D is part of an anatomical reconstruction built on MRI-derived anatomy. Download the [part_of 4.0 OBJ archive at 99% reduction](https://dbarchive.biosciencedbc.jp/data/bodyparts3d/LATEST/partof_BP3D_4.0_obj_99.zip) and extract only FJ2810.obj. PlayerX intersects mesh edges with transverse planes at 10 mm intervals. Compute the second-to-98th percentile span along each horizontal axis and average sides. Smooth, divide by the mean for that limb and retain two relative dimensions per section. The 61 leg and 33 arm levels influence the existing shape with a light blend and fades at the endpoints. These proportions come from a single reference. They do not measure athletic performance or predict the shape of an individual.

## Reproduce locally

Keep source files outside the project. Python 3, NumPy and SciPy are needed only to rebuild the fields. Run the following in the project directory. The scripts validate the input digests before comparing generated C# tables.

```sh
python3 Tools/bake_scan.py /path/to/Head.fbx --check
python3 Tools/bake_limbs.py /path/to/FJ2810.obj --check
```

| File | SHA-256 |
| --- | --- |
| Head.fbx | `88fb05d9917f020e41c629a4a06b4969d145dad50846b0e5319fc0755e7dbf8b` |
| FJ2810.obj | `7d5fa2f0de617feb2616082900d8bc7319591b6ce7c0aba10f074573b9f95f0b` |

Omit `--check` to regenerate the two tables. Keep the credits with derivatives. No endorsement is implied.
