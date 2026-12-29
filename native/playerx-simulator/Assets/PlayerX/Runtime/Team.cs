using PlayerX.Simulation;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlayerX.Practice
{
    // One shared pair of meshes, one animated skeleton and one material per player.
    internal sealed class Team
    {
        private const string Folder = "Footballer/";
        private readonly Mesh detail, distance;
        private readonly Athlete[] athletes = new Athlete[Pitch.Count + 1];

        private sealed class Athlete
        {
            public readonly Transform Root;
            public readonly SkinnedMeshRenderer Skin;
            public readonly Material Kit;
            public readonly Transform[] Bones;
            public readonly PlayerPose Pose = new PlayerPose();

            public Athlete(Transform parent, FootballerData model, Shader shader, int slot)
            {
                bool keeper = slot == Pitch.Count;
                bool attack = slot < Pitch.Attackers;
                Root = new GameObject(keeper ? "Goalkeeper" : "Player " + Pitch.Number(slot)).transform;
                Root.SetParent(parent, false);
                Bones = new Transform[model.bones.Length];
                for (int j = 0; j < Bones.Length; j++)
                {
                    var joint = model.bones[j];
                    var bone = Bones[j] = new GameObject(joint.name).transform;
                    bone.SetParent(joint.parent < 0 ? Root : Bones[joint.parent], false);
                    bone.localPosition = XYZ(joint.position);
                }
                Skin = Root.gameObject.AddComponent<SkinnedMeshRenderer>();
                Skin.rootBone = Root;
                Skin.bones = Bones;
                Skin.quality = SkinQuality.Bone4;
                Skin.shadowCastingMode = ShadowCastingMode.Off;
                Skin.receiveShadows = false;
                Skin.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                Skin.skinnedMotionVectors = false;
                Kit = new Material(shader);
                Kit.SetTexture("_Skin", Resources.Load<Texture2D>(Folder + (slot % 3 == 1 ? "skin-dark" : "skin-light")));
                Kit.SetTexture("_Hair", Resources.Load<Texture2D>(Folder + "hair-short"));
                Kit.SetColor("_Jersey", keeper ? Tint(0x55d6fc) : attack ? Tint(Ground.Lime) : Tint(0xff654b));
                Kit.SetColor("_Trim", keeper ? Tint(0x082b44) : attack ? Tint(0x0b231a) : Tint(0x822332));
                Kit.SetColor("_Boot", slot % 2 == 0 ? Tint(0xecefe1) : Tint(0x162332));
                Kit.SetFloat("_Keeper", keeper ? 1 : 0);
                Skin.sharedMaterial = Kit;
            }

            public void Place(Vector3 position, Mesh mesh, bool visible)
            {
                Skin.enabled = visible;
                if (!visible) return;
                if (Skin.sharedMesh != mesh)
                {
                    Skin.sharedMesh = mesh;
                    Skin.localBounds = new Bounds(Vector3.up * .94f, new Vector3(3.2f, 2.9f, 3.2f));
                }
                Root.localPosition = position - Vector3.up * Pose.Drop;
                Root.localRotation = Quaternion.Euler(0, Pose.Yaw, 0);
                for (int j = 0; j < Bones.Length; j++)
                {
                    var rotation = Pose.Local[j];
                    Bones[j].localRotation = Quaternion.AngleAxis(rotation.Z, Vector3.forward)
                                             * Quaternion.Euler(rotation.X, rotation.Y, 0);
                }
            }
        }

        public Team(Transform parent)
        {
            var model = Read("player-mesh");
            detail = MakeMesh(model);
            distance = MakeMesh(Read("player-mesh-low"));
            Shader shader = Resources.Load<Shader>("PlayerXAthlete");
            for (int i = 0; i < athletes.Length; i++) athletes[i] = new Athlete(parent, model, shader, i);
        }

        public static FootballerData Read(string asset) =>
            JsonUtility.FromJson<FootballerData>(Resources.Load<TextAsset>(Folder + asset).text);

        private static Color32 Tint(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        private static Vector3 XYZ(float[] v) => new Vector3(v[0], v[1], v[2]);

        private static Mesh MakeMesh(FootballerData model)
        {
            var data = new FootballerData.Decoded(model);
            var vertices = new Vector3[model.vertexCount];
            var normals = new Vector3[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var surfaces = new Vector2[vertices.Length];
            var weights = new BoneWeight[vertices.Length];
            var poses = new Matrix4x4[model.bones.Length];
            for (int i = 0; i < poses.Length; i++)
            {
                var joint = model.bones[i];
                var parent = joint.parent < 0 ? Matrix4x4.identity : poses[joint.parent];
                poses[i] = Matrix4x4.Translate(-XYZ(joint.position)) * parent;
            }
            for (int i = 0; i < vertices.Length; i++)
            {
                int v = 3 * i, u = 2 * i, w = 4 * i;
                vertices[i] = new Vector3(data.Positions[v], data.Positions[v + 1], data.Positions[v + 2]) / model.positionScale;
                normals[i] = new Vector3(data.Normals[v], data.Normals[v + 1], data.Normals[v + 2]) / 32767;
                uv[i] = new Vector2(data.UV[u], data.UV[u + 1]) / model.uvScale;
                surfaces[i] = new Vector2(data.Surface[i], vertices[i].y);
                weights[i] = new BoneWeight
                {
                    boneIndex0 = data.Bones[w], boneIndex1 = data.Bones[w + 1],
                    boneIndex2 = data.Bones[w + 2], boneIndex3 = data.Bones[w + 3],
                    weight0 = data.Weights[w] / 255f, weight1 = data.Weights[w + 1] / 255f,
                    weight2 = data.Weights[w + 2] / 255f, weight3 = data.Weights[w + 3] / 255f
                };
            }
            return new Mesh
            {
                name = "PlayerX athlete " + vertices.Length,
                vertices = vertices, normals = normals, uv = uv, uv2 = surfaces,
                boneWeights = weights, bindposes = poses, triangles = data.Triangles
            };
        }

        public void Outfield(int slot, Vector3 position, Frame a, Frame b, float t, bool hidden, bool close)
        {
            var athlete = athletes[slot];
            athlete.Pose.Outfield(a, b, t, slot);
            athlete.Place(position, close ? detail : distance, !hidden);
        }

        public void Goalkeeper(Vector3 position, Keeper keeper, bool close)
        {
            var athlete = athletes[Pitch.Count];
            athlete.Pose.InGoal(keeper);
            athlete.Place(position, close ? detail : distance, true);
        }

        public void Dispose()
        {
            foreach (var athlete in athletes)
            {
                Object.Destroy(athlete.Kit);
                Object.Destroy(athlete.Root.gameObject);
            }
            Object.Destroy(detail);
            Object.Destroy(distance);
        }
    }
}
