using PlayerX.Simulation;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlayerX.Practice
{
    // One full mesh per build, one animated skeleton and one material per player.
    internal sealed class Team
    {
        private const string Folder = "Footballer/";
        private readonly Mesh[] detail = new Mesh[Build.Count];
        private readonly Shader single, full;
        private static readonly int MaterialLevel = Shader.PropertyToID("_MaterialLevel");
        private readonly Athlete[] athletes;
        private Light avatarSun;

        private sealed class Athlete
        {
            public readonly Transform Root;
            public PlayerAppearance Avatar;
            public bool Visible { get; private set; }
            public Transform[] Joints => Avatar ? Avatar.Motion.Bones : Bones;
            public Transform Model => Avatar ? Avatar.transform : Root;
            private readonly float scale;
            public readonly SkinnedMeshRenderer Skin;
            public readonly Material Kit;
            private readonly Color jersey, trim;
            public readonly Texture2D Number;
            public readonly Transform[] Bones;
            public readonly PlayerPose Pose = new PlayerPose();
            private static readonly int Blink = Shader.PropertyToID("_Blink");
            private static readonly int Expression = Shader.PropertyToID("_Expression");
            private static readonly int Drape = Shader.PropertyToID("_Drape");
            private static readonly int HeadShade = Shader.PropertyToID("_HeadShade");
            private static readonly int LeftArm = Shader.PropertyToID("_LeftArmShade");
            private static readonly int RightArm = Shader.PropertyToID("_RightArmShade");
            private static readonly int ContactBones = Shader.PropertyToID("_KitBones");
            private readonly Garment.Anchor[] anchors;
            private readonly Vector4[] contacts = new Vector4[Garment.Count];
            private readonly MeshRenderer hair;

            public Athlete(Transform parent, FootballerData model, Shader shader, Mesh body, int slot, ViewAssets assets,
                           Texture grass, Texture boots, HairMesh.Scalp scalp, FormatPlayer player,
                           Texture2D[] prints, (Mesh mesh,int tint)[] haircuts)
            {
                bool keeper = slot == Pitch.Count;
                bool attack = slot < Pitch.Attackers;
                int shirt = player?.Number ?? (keeper ? 1 : Pitch.Number(slot));
                Root = new GameObject(player == null ? keeper ? "Goalkeeper" : "Player " + shirt :
                    (player.Side == 0 ? "Red " : "Blue ") + shirt).transform;
                Root.SetParent(parent, false);
                var build = Build.For(slot);
                scale = build.Scale;
                anchors = Garment.Anchors(build);
                Root.localScale = Vector3.one * scale;
                var rig = Anatomy.Skeleton(model, build, !keeper);
                Bones = new Transform[rig.Length];
                for (int order = 0; order < Bones.Length; order++)
                {
                    int j = Anatomy.Joint(order);
                    var joint = rig[j];
                    var bone = Bones[j] = new GameObject(joint.name).transform;
                    bone.SetParent(joint.parent < 0 ? Root : Bones[joint.parent], false);
                    bone.localPosition = XYZ(joint.position);
                }
                Skin = Root.gameObject.AddComponent<SkinnedMeshRenderer>();
                Skin.rootBone = Root;
                Skin.updateWhenOffscreen = !Application.isPlaying;
                Skin.sharedMesh = body;
                Skin.bones = Bones;
                Skin.localBounds = new Bounds(Vector3.up * .94f, new Vector3(3.2f, 3.4f, 3.2f));
                Skin.quality = SkinQuality.Bone4;
                Skin.shadowCastingMode = ShadowCastingMode.Off;
                Skin.receiveShadows = false;
                Skin.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                Skin.skinnedMotionVectors = false;
                Kit = assets.Keep(new Material(shader));
                Kit.SetTexture("_FieldTex", grass);
                Number = prints[shirt];
                if (!Number)
                {
                    const int size = ShirtPrint.Size;
                    Number = assets.Keep(new Texture2D(size, size, TextureFormat.RGBA32, true, true));
                    Number.wrapMode = TextureWrapMode.Clamp;
                    Number.filterMode = FilterMode.Trilinear;
                    var ink = new Color32[size * size];
                    for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        ink[y * size + x] = new Color32(ShirtPrint.Ink(shirt,x,y) ? (byte)255 : (byte)0,
                            ShirtPrint.Front(x,y),0,255);
                    Number.SetPixels32(ink);
                    Number.Apply(true, true);
                    prints[shirt] = Number;
                }
                Kit.SetTexture("_Print", Number);
                Kit.SetTexture("_Skin", Resources.Load<Texture2D>(Folder + (slot % 3 == 1 ? "skin-dark" : "skin-light")));
                Kit.SetTexture("_Hair", Resources.Load<Texture2D>(Folder + "hair-short"));
                Kit.SetTexture("_Faces", Resources.Load<Texture2D>(Folder + "portraits"));
                Portrait face = Portrait.At(slot);
                Kit.SetVector("_Features", new Vector4(face.Centre, face.Eyes, face.HalfSpan, face.LipDistance));
                Kit.SetVector("_Finish", new Vector4(face.Tint, face.Hair, 0, 0));
                Kit.SetTexture("_BootMap",boots);
                Kit.SetFloat("_Keeper", keeper ? 1 : 0);
                Skin.sharedMaterial = Kit;
                jersey = keeper ? Tint(0x55d6fc) : attack ? Tint(0xffda28) : Tint(0xf64a65);
                trim = keeper ? Tint(0x082b44) : attack ? Tint(0x141923) : Tint(0x32182d);
                if (player != null)
                {
                    bool home = player.Side == 0;
                    jersey = keeper ? Tint(home ? 0xfabd24 : 0x31d8ac) : Tint(home ? 0xe63143 : 0x2372ed);
                    trim = Tint(home ? 0x49162b : 0x0d2151);
                }
                PlayerAppearance.DressAcademy(Skin, jersey, trim);
                if (!haircuts[slot].mesh) haircuts[slot] = Haircut(slot,assets,scalp);
                hair = MakeHair(haircuts[slot].mesh,haircuts[slot].tint);
            }

            public void SetShader(Shader shader)
            {
                if (Kit.shader == shader) return;
                Kit.shader = shader;
                PlayerAppearance.DressAcademy(Skin, jersey, trim);
            }

            private static (Mesh,int) Haircut(int slot, ViewAssets assets, HairMesh.Scalp scalp)
            {
                var locks = new HairMesh(slot,scalp);
                var mesh = assets.Keep(new Mesh { name = "PlayerX hair " + slot });
                var vertices = new Vector3[locks.Points.Length];
                var normals = new Vector3[vertices.Length];
                var uv = new Vector2[vertices.Length];
                var surface = new Vector2[vertices.Length];
                for (int i = 0; i < vertices.Length; i++)
                {
                    var p = locks.Points[i];
                    var n = locks.Normals[i];
                    var s = locks.Strand[i];
                    vertices[i] = new Vector3(p.X,p.Y,p.Z);
                    normals[i] = new Vector3(n.X,n.Y,n.Z);
                    uv[i] = new Vector2(s.X,s.Y);
                    surface[i] = new Vector2(11,s.Z);
                }
                mesh.vertices = vertices;
                mesh.normals = normals;
                mesh.uv = uv;
                mesh.uv2 = surface;
                mesh.triangles = locks.Triangles;
                mesh.UploadMeshData(true);
                return (mesh,locks.Tint);
            }

            private MeshRenderer MakeHair(Mesh mesh,int tint)
            {
                var go = new GameObject("Hair",typeof(MeshFilter),typeof(MeshRenderer));
                go.transform.SetParent(Bones[1],false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.enabled = false;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                Kit.SetColor("_HairColour",Tint(tint));
                renderer.sharedMaterial = Kit;
                return renderer;
            }

#if UNITY_EDITOR
            private readonly MaterialPropertyBlock dye = new MaterialPropertyBlock();

            // Allow one 8-bit channel step after a linear/sRGB round trip.
            private static bool SameDye(Color a,Color b) =>
                Mathf.Abs(a.r-b.r) <= .004f && Mathf.Abs(a.g-b.g) <= .004f && Mathf.Abs(a.b-b.b) <= .004f;

            public void Validate(Mesh expected, bool visible, Shader shader, VisualBudget budget)
            {
                Mesh body = Skin.sharedMesh;
                Mesh locks = hair.GetComponent<MeshFilter>().sharedMesh;
                Skin.GetPropertyBlock(dye);
                if (!SameDye(Kit.GetColor("_Jersey"),jersey) || !SameDye(Kit.GetColor("_Trim"),trim) ||
                    !SameDye(dye.GetColor("_Jersey"),jersey) || !SameDye(dye.GetColor("_Trim"),trim))
                    throw new System.InvalidOperationException("Academy kit colours changed on " + Root.name);
                if (Visible != visible || (Avatar && !Avatar.IsVisible(visible)) ||
                    Skin.enabled != (visible && !Avatar) || hair.enabled != (visible && !Avatar) ||
                    !Skin.gameObject.activeInHierarchy || !hair.gameObject.activeInHierarchy ||
                    !body || body != expected || body.subMeshCount != 1 || body.GetTopology(0) != MeshTopology.Triangles ||
                    body.GetIndexCount(0) != 3*VisualBudget.BodyTriangles || body.blendShapeCount != AthleteDetail.Count ||
                    !locks || locks.subMeshCount != 1 || locks.GetTopology(0) != MeshTopology.Triangles ||
                    locks.GetIndexCount(0) != 3*VisualBudget.HairTriangles ||
                    Skin.sharedMaterial != Kit || hair.sharedMaterial != Kit || Kit.shader != shader ||
                    Kit.GetTexture("_BootMap") != Resources.Load<Texture2D>(FootballerData.Decoded.BootMap) ||
                    Kit.GetFloat(MaterialLevel) != (float)budget.Mode ||
                    Kit.passCount != (budget.Silhouette ? 2 : 1))
                    throw new System.InvalidOperationException("Unexpected detail or visibility on " + Root.name);
            }
#endif

            public void Place(Vector3 position, bool visible, AthleteDetail detail,float yaw=0)
            {
                Visible = visible;
                Skin.enabled = hair.enabled = visible && !Avatar;
                if (Avatar) Avatar.Show(visible);
                if (!visible) return;
                for (int k = 0; k < AthleteDetail.Count; k++)
                    Skin.SetBlendShapeWeight(k,100*detail.Weight(k));
                Kit.SetFloat(Blink,Pose.Blink);
                Kit.SetVector(Expression,new Vector4(detail.Breath,detail.Focus,detail.Smile,detail.Gaze));
                Kit.SetVector(Drape,new Vector4(detail.Weight(3) - detail.Weight(4),detail.Weight(5),
                                                detail.Weight(6) - detail.Weight(7),0));
                // Rotate both hip sockets around the same pelvis, including
                // the independent left/right leg roots during a keeper dive.
                Root.localRotation = Quaternion.Euler(0,Pose.Yaw+yaw,0) * Quaternion.AngleAxis(Pose.Bank,Vector3.forward);
                Root.localPosition = position + scale * (Vector3.up*(.925f - Pose.Drop) -
                                                         Root.localRotation * (Vector3.up*.925f));
                for (int j = 0; j < Pose.Local.Length; j++)
                {
                    var rotation = Pose.Local[j];
                    Bones[j].localRotation = Quaternion.AngleAxis(rotation.Z, Vector3.forward)
                                             * Quaternion.Euler(rotation.X, rotation.Y, 0);
                }
                for (int j = 0; j < anchors.Length; j++)
                {
                    var anchor = anchors[j];
                    Vector3 p = Bones[anchor.Joint].TransformPoint(anchor.Local.X,anchor.Local.Y,anchor.Local.Z);
                    contacts[j] = new Vector4(p.x,p.y,p.z,anchor.Radius*scale);
                }
                Kit.SetVectorArray(ContactBones,contacts);
                Vector3 centre = Bones[1].TransformPoint(0,.102f,.035f);
                Kit.SetVector(HeadShade,new Vector4(centre.x,centre.y,centre.z,.112f*scale));
                Vector4 Shade(int joint)
                {
                    Vector3 p = Bones[joint].position;
                    return new Vector4(p.x,p.y,p.z,.076f*scale);
                }
                Kit.SetVector(LeftArm,Shade(3));
                Kit.SetVector(RightArm,Shade(6));
                for (int j = FingerRig.Start; j < Bones.Length; j++)
                {
                    var a = FingerRig.Angles(j,detail);
                    Bones[j].localRotation = Quaternion.AngleAxis(a.Z,Vector3.forward)*Quaternion.Euler(a.X,a.Y,0);
                }
            }
            public void Restore()
            {
                if (!Avatar) return;
                Avatar.gameObject.SetActive(false);
                Object.Destroy(Avatar.gameObject);
                Avatar = null;
                Skin.enabled = hair.enabled = Visible;
            }
        }

        public Team(Transform parent, ViewAssets assets, Texture grass, FootballTakes takes, PlayerAppearance reviewedOutfield,
                    FormatGame match = null)
        {
            athletes = new Athlete[match?.Players.Length ?? (Pitch.Count+1)];
            var prints = new Texture2D[12];
            var haircuts = new (Mesh mesh,int tint)[Pitch.Count+1];
            var model = Read("player-mesh");
            var boots = Resources.Load<Texture2D>(FootballerData.Decoded.BootMap);
            if (!boots) throw new System.InvalidOperationException("Missing PlayerX boot texture");
            var body = Prepare(model, detail, assets);
            var scalp = new HairMesh.Scalp(model,body);
            full = Resources.Load<Shader>("PlayerXAthlete");
            single = Resources.Load<Shader>("PlayerXSingle");
            if (!full || !single) throw new System.InvalidOperationException("Missing athlete shader");
            for (int i = 0; i < athletes.Length; i++)
            {
                var player = match?.Players[i];
                int slot = player?.Appearance ?? i;
                athletes[i] = new Athlete(parent,model,full,detail[Build.Profile(slot)],slot,assets,
                                          grass,boots,scalp,player,prints,haircuts);
                athletes[i].Pose.Takes = takes;
            }
            if (match != null || !reviewedOutfield || !Application.isPlaying) return;
            try
            {
                if (reviewedOutfield.gameObject.scene.IsValid())
                    throw new System.InvalidOperationException("Assign a prefab asset instead of another scene player.");
                reviewedOutfield.CheckSource();
                for (int i = 0; i < Pitch.Count; ++i)
                {
                    var avatar = Object.Instantiate(reviewedOutfield, parent, false);
                    athletes[i].Avatar = avatar;
                    avatar.Configure(Pitch.Number(i), i >= Pitch.Attackers);
                }
                // The native kit and pitch implement their own lighting. Imported
                // skinned materials need a conventional key following the same sun.
                avatarSun = new GameObject("Humanoid key").AddComponent<Light>();
                avatarSun.transform.SetParent(parent,false);
                avatarSun.type = LightType.Directional;
                avatarSun.shadows = LightShadows.Soft;
            }
            catch (System.Exception failure) { RestoreSquad(failure); }
        }

        private void RestoreSquad(System.Exception failure)
        {
            foreach (var actor in athletes) actor.Restore();
            if (avatarSun) avatarSun.enabled = false;
            Debug.LogWarning("PlayerX restored the academy squad. " + failure.Message);
        }

        public static FootballerData Read(string asset) =>
            JsonUtility.FromJson<FootballerData>(Resources.Load<TextAsset>(Folder + asset).text);

        private static Color32 Tint(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        private static Vector3 XYZ(float[] v) => new Vector3(v[0], v[1], v[2]);

        private static FootballerData.Decoded Prepare(FootballerData model, Mesh[] meshes, ViewAssets assets)
        {
            var data = new FootballerData.Decoded(model);
            Anatomy.SplitSpine(data, model.positionScale);
            var packet = Resources.Load<TextAsset>(FootballerData.Decoded.BootPath);
            if (!packet) throw new System.InvalidOperationException("Missing PlayerX boot mesh");
            var geometry = data.DetailedFace(model.positionScale).DetailedBody(model.positionScale, packet.bytes);
            for (int i = 0; i < meshes.Length; i++)
                meshes[i] = MakeMesh(model, geometry, Build.At(i), assets, i != Build.Profile(Pitch.Count));
            return data;
        }

        private static Mesh MakeMesh(FootballerData model, FootballerData.Decoded data, Build build, ViewAssets assets, bool fingers)
        {
            var vertices = new Vector3[data.Surface.Length];
            var normals = new Vector3[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var surfaces = new Vector2[vertices.Length];
            var panel = new Vector2[vertices.Length];
            var weights = new BoneWeight[vertices.Length];
            var rig = Anatomy.Skeleton(model, build, fingers);
            var poses = new Matrix4x4[rig.Length];
            for (int order = 0; order < poses.Length; order++)
            {
                int i = Anatomy.Joint(order);
                var joint = rig[i];
                var parent = joint.parent < 0 ? Matrix4x4.identity : poses[joint.parent];
                poses[i] = Matrix4x4.Translate(-XYZ(joint.position)) * parent;
            }
            for (int i = 0; i < vertices.Length; i++)
            {
                int u = 2 * i, w = 4 * i;
                Anatomy.Shape(data, model.positionScale, i, build, out var pos, out var norm);
                // Material groups never share vertices. Reuse the panel and
                // height channels on close faces without adding a draw call.
                bool face = Portrait.IsHead(data.Surface[i], pos.Y);
                var rest = pos;
                Anatomy.Refine(data.Surface[i], build, ref pos, ref norm);
                vertices[i] = new Vector3(pos.X, pos.Y, pos.Z);
                normals[i] = new Vector3(norm.X, norm.Y, norm.Z);
                uv[i] = new Vector2(data.UV[u], data.UV[u + 1]) / model.uvScale;
                surfaces[i] = new Vector2(data.Surface[i], vertices[i].y);
                panel[i] = new Vector2(pos.X, pos.Z);
                // Encode the dorsal direction only on close hands. This
                // follows flexion without having to reconstruct a tangent.
                if (data.Surface[i] == 1)
                    panel[i] = new Vector2(2 + Mathf.Sign(pos.X)*norm.X,rest.Z);
                if (face)
                {
                    var location = Portrait.Register(rest.X, rest.Y);
                    surfaces[i] = new Vector2(10, Portrait.Coverage(rest.Y, rest.Z));
                    panel[i] = new Vector2(location.X, location.Y);
                }
                if (fingers && data.Surface[i] == 1 && pos.Y < .782f)
                {
                    var hand = FingerRig.Bind(pos,build);
                    weights[i] = new BoneWeight {
                        boneIndex0=hand.A, boneIndex1=hand.B, boneIndex2=hand.C, boneIndex3=hand.D,
                        weight0=hand.Wa, weight1=hand.Wb, weight2=hand.Wc, weight3=hand.Wd
                    };
                    continue;
                }
                weights[i] = new BoneWeight
                {
                    boneIndex0 = data.Bones[w], boneIndex1 = data.Bones[w + 1],
                    boneIndex2 = data.Bones[w + 2], boneIndex3 = data.Bones[w + 3],
                    weight0 = data.Weights[w] / 255f, weight1 = data.Weights[w + 1] / 255f,
                    weight2 = data.Weights[w + 2] / 255f, weight3 = data.Weights[w + 3] / 255f
                };
            }
            var mesh = assets.Keep(new Mesh());
            mesh.name = "PlayerX athlete " + vertices.Length;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.uv2 = surfaces;
            mesh.uv3 = panel;
            mesh.boneWeights = weights;
            mesh.bindposes = poses;
            mesh.triangles = data.Triangles;
            var delta = new Vector3[vertices.Length];
            var bends = new Vector3[vertices.Length];
            for (int shape = 0; shape < AthleteDetail.Count; shape++)
            {
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 p = vertices[i];
                    Vector3 n = normals[i];
                    var bind = new System.Numerics.Vector3(p.x,p.y,p.z);
                    var normal = new System.Numerics.Vector3(n.x,n.y,n.z);
                    var d = AthleteDetail.Delta(shape,data.Surface[i],bind,normal,build);
                    delta[i] = new Vector3(d.X,d.Y,d.Z);
                    if (AthleteDetail.IsHand(shape)) continue;
                    var bend = d == default ? default : AthleteDetail.NormalDelta(shape,data.Surface[i],bind,normal);
                    bends[i] = new Vector3(bend.X,bend.Y,bend.Z);
                }
                mesh.AddBlendShapeFrame("PlayerX " + shape,100,delta,AthleteDetail.IsHand(shape) ? null : bends,null);
            }
            mesh.UploadMeshData(true);
            return mesh;
        }

        internal MatchMotion.Layer Movement(int slot) => athletes[slot].Pose.MatchLayer;

        public void Configure(VisualBudget budget)
        {
            Shader shader = budget.Silhouette ? full : single;
            foreach (var actor in athletes)
            {
                actor.SetShader(shader);
                actor.Kit.SetFloat(MaterialLevel,(float)budget.Mode);
            }
        }

#if UNITY_EDITOR
        internal (int count,int triangles) Imported()
        {
            int count = 0, triangles = 0;
            foreach (var actor in athletes)
            {
                if (!actor.Visible || !actor.Avatar) continue;
                ++count;
                triangles += actor.Avatar.TriangleCount;
            }
            return (count, triangles);
        }

        internal int Validate(int hidden, VisualBudget budget)
        {
            int visible = 0;
            for (int slot = 0; slot < athletes.Length; slot++)
            {
                athletes[slot].Validate(detail[Build.Profile(slot)],slot != hidden,budget.Silhouette ? full : single,budget);
                if (athletes[slot].Visible) visible++;
            }
            return visible;
        }
#endif

        internal void MatchField(Vector4 dimensions)
        {
            foreach (var actor in athletes) actor.Kit.SetVector("_MatchField", dimensions);
        }

        internal void MatchActor(FormatPlayer player, Vector3 position, float blend, bool visible)
        {
            var actor = athletes[player.Index];
            if (!visible) { actor.Place(position,false,default); return; }
            int slot = player.Appearance;
            Frame a = player.From, b = player.To;
            bool keeper = player.Role == FormatRole.Keeper;
            if (keeper) actor.Pose.InGoal(KeeperPose.Sample(a,b,blend));
            else actor.Pose.Outfield(a,b,blend,slot);
            actor.Place(position,true,new AthleteDetail(a,b,blend,slot),keeper && player.Side == 0 ? 180 : 0);
        }

        public void Outfield(int slot, Vector3 position, Frame a, Frame b, float t, bool hidden, Vector3 ball)
        {
            var athlete = athletes[slot];
            athlete.Pose.Outfield(a, b, t, slot);
            athlete.Place(position,!hidden,hidden ? default : new AthleteDetail(a,b,t,slot));
            if (hidden || !athlete.Avatar) return;
            try
            {
                var pitch = athlete.Root.parent;
                if (!athlete.Avatar.Motion.Sample(a,b,t,slot,athlete.Bones,pitch.TransformPoint(position),
                    pitch.TransformPoint(ball),pitch.rotation*Quaternion.Euler(0,athlete.Pose.Yaw,0)))
                    throw new System.InvalidOperationException("The selected Animator did not evaluate its IK Pass.");
            }
            catch (System.Exception failure) { RestoreSquad(failure); }
        }

        public void Goalkeeper(Vector3 position, KeeperPose keeper, Frame a, Frame b, float t)
        {
            var athlete = athletes[Pitch.Count];
            athlete.Pose.InGoal(keeper);
            athlete.Place(position,true,new AthleteDetail(a,b,t,Pitch.Count));
        }

        internal void FrameDetail(Camera camera, int slot, DetailView framing)
        {
            var athlete = athletes[slot];
            if (!athlete.Visible || athlete.Skin.sharedMesh != detail[Build.Profile(slot)])
                throw new System.InvalidOperationException("Portrait requires the visible, detailed athlete.");
            camera.orthographic = false;
            if (framing == DetailView.Hand)
            {
                Transform wrist = athlete.Joints[7];
                camera.fieldOfView = 29;
                camera.transform.position = wrist.TransformPoint(.43f,-.12f,.15f);
                camera.transform.LookAt(wrist.TransformPoint(-.019f,-.098f,-.018f));
                return;
            }
            if (framing == DetailView.Stride)
            {
                camera.fieldOfView = 35;
                camera.transform.position = athlete.Model.TransformPoint(-3.3f,1.01f,.4f);
                camera.transform.LookAt(athlete.Model.TransformPoint(0,.94f,0));
                return;
            }
            Transform head = athlete.Joints[1];
            bool profile = framing == DetailView.Profile;
            camera.fieldOfView = profile ? 21 : 23;
            float angle = slot % 2 == 0 ? .29f : -.32f;
            camera.transform.position = profile ? head.TransformPoint(.918f,.104f,.67f)
                                                : head.TransformPoint(angle,.104f,1.078f);
            camera.transform.LookAt(head.TransformPoint(0, .076f, .085f));
        }

        public void Illuminate(int keyId,Vector4 key,int airId,Vector4 air)
        {
            if (avatarSun && avatarSun.enabled)
            {
                avatarSun.transform.localRotation = Quaternion.LookRotation(new Vector3(-key.x,-key.y,-key.z));
                avatarSun.color = Color.Lerp(Color.white, new Color(1,.79f,.66f), air.y);
                avatarSun.intensity = .85f + .3f*air.w;
            }
            foreach (var athlete in athletes)
            {
                athlete.Kit.SetVector(keyId,key);
                athlete.Kit.SetVector(airId,air);
            }
        }

        public void Shadows(Geometry g, Transform pitch, StadiumLight light, VisualBudget budget)
        {
            Vector3 ray = new Vector3(light.Cast.X,0,light.Cast.Y);
            Vector3 Project(Vector3 p) => p + ray*Mathf.Max(0,p.y);
            foreach (var athlete in athletes)
            {
                if (!athlete.Visible) continue;
                Vector3 At(int joint) => pitch.InverseTransformPoint(athlete.Joints[joint].position);
                Vector3 hips = At(0), neck = At(1);
                Vector3 head = pitch.InverseTransformPoint(athlete.Joints[1].TransformPoint(0,.1f,.035f));
                float scale = athlete.Model.localScale.x;
                // The full shader already projects the opaque core. Give it
                // only the soft halo. Lower budgets use the moving skeleton.
                float density = light.Air.W*(budget.Silhouette && !athlete.Avatar ? .10f : .45f);
                void Cast(Vector3 a, Vector3 b, float width, float opacity)
                {
                    float blur = .019f*Mathf.Max(0,a.y+b.y);
                    g.Penumbra(Project(a),Project(b),width*scale+blur,density*opacity);
                }
                g.Contact(hips, .51f, .43f, .20f);
                Cast(hips,neck,.28f,.84f);
                Cast(neck,head,.139f,.85f);
                for (int side = 0; side < 2; side++)
                {
                    int leg = side == 0 ? 8 : 11;
                    int arm = side == 0 ? 2 : 5;
                    if (budget.Limbs)
                    {
                        Vector3 knee = At(leg+1), elbow = At(arm+1);
                        Cast(At(leg),knee,.131f,.72f);
                        Cast(knee,At(leg+2),.093f,.79f);
                        Cast(At(arm),elbow,.087f,.58f);
                        Cast(elbow,At(arm+2),.073f,.55f);
                    }
                    else Cast(At(leg),At(leg+2),.125f,.75f);
                }
                if (light.Key.W > 0 && budget.Limbs)
                {
                    // A second bank spills in from the far corner at night.
                    Vector3 Far(Vector3 p) => p - ray*(.59f*Mathf.Max(0,p.y));
                    g.Penumbra(Far(hips),Far(head),.37f*scale,.105f*light.Key.W);
                }
                for (int j = 10; j <= 13; j += 3)
                {
                    Vector3 sole = pitch.InverseTransformPoint(athlete.Joints[j].TransformPoint(0,-.074f,.046f));
                    float load = Mathf.Clamp01(1 - sole.y * 3.8f);
                    g.Contact(sole, .183f, .156f, load * .55f);
                }
            }
        }
    }
}
