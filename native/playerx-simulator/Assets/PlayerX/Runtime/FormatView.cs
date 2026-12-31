using PlayerX.Simulation;
using UnityEngine;

namespace PlayerX.Practice
{
    // Match-only presentation. The practice Session and its timeline are
    // never resized to represent the two larger squads.
    internal sealed class FormatView : System.IDisposable
    {
        private readonly ViewAssets assets = new ViewAssets();
        private readonly Geometry shape = new Geometry();
        private readonly Transform pitch, football;
        private readonly Mesh markers, contacts;
        private readonly Material material;
        private readonly ModernStadium stadium;
        internal void RefreshStillSigns() => stadium.RefreshStillSigns();
        private readonly Team team;
        private readonly Plane[] planes = new Plane[6];
        private readonly VisualBudget budget;
        private readonly Lighting conditions;
        private readonly FormatGame game;
        private readonly Camera lens;
        private static readonly int BallCentre = Shader.PropertyToID("_BallCentre");
        private static readonly int Key = Shader.PropertyToID("_MatchKey");
        private static readonly int Air = Shader.PropertyToID("_MatchAir");
        internal int CameraMode { get; private set; }
        private float angle, elevation=31, distance=24;
        private Vector3 focus;
        private bool cut=true;

        internal FormatView(Transform root,FormatGame match,VisualMode requested,Lighting light,FootballTakes takes)
        {
            game=match;
            conditions=light;
            var field=game.Field;
            budget=new VisualBudget(requested,Application.isMobilePlatform,
                                    SystemInfo.systemMemorySize,SystemInfo.graphicsMemorySize);
            try
            {
                pitch=assets.Keep(new GameObject("PlayerX match")).transform;
                pitch.SetParent(root,false);
                var grass=assets.Keep(new Texture2D(TurfPattern.Size,TurfPattern.Size,TextureFormat.RGBA32,true,true));
                grass.wrapMode=TextureWrapMode.Repeat;
                grass.filterMode=FilterMode.Trilinear;
                grass.SetPixelData(TurfPattern.Create(),0);
                grass.Apply(true,true);
                grass.anisoLevel=budget.Silhouette ? 8 : budget.Limbs ? 4 : 1;
                var dimensions=new Vector4(field.Length*.5f,field.Width*.5f,field.GoalWidth,field.Bar);
                material=assets.Keep(new Material(Resources.Load<Shader>("PlayerXMatch")));
                material.SetTexture("_FieldTex",grass);
                material.SetVector("_MatchField",dimensions);
                team=new Team(pitch,assets,grass,takes,null,game);
                team.Configure(budget);
                team.MatchField(dimensions);
                Ground.Build(shape,field);
                Layer("Pitch and both nets",material,out _,true);
                stadium=new ModernStadium(pitch,assets,material,World(field.Centre),field.Length,field.Width);
                shape.Football();
                Layer("Match ball",material,out football,true);
                markers=Layer("Active player",material,out _);
                contacts=Layer("Ground contact",assets.Keep(new Material(Resources.Load<Shader>("PlayerXContact"))),out _);
                var cameraObject=new GameObject("Match camera");
                cameraObject.transform.SetParent(pitch,false);
                lens=cameraObject.AddComponent<Camera>();
                lens.tag="MainCamera";
                lens.clearFlags=CameraClearFlags.SolidColor;
                lens.backgroundColor=new Color32(178,204,220,255);
                lens.nearClipPlane=.06f;
                lens.farClipPlane=320;
                lens.allowMSAA=budget.Mode!=VisualMode.Performance;
                Draw(0);
            }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            if (pitch) pitch.gameObject.SetActive(false);
            stadium?.Dispose();
            assets.Dispose();
        }

        private Mesh Layer(string name,Material surface,out Transform layer,bool stationary=false)
        {
            var mesh=ModernStadium.Layer(pitch,assets,surface,name,out var renderer);
            layer=renderer.transform;
            if (stationary)
            {
                shape.Write(mesh);
                mesh.UploadMeshData(true);
                shape.Clear();
            }
            else mesh.MarkDynamic();
            return mesh;
        }

        private static Vector3 World(Point p) => new Vector3(p.X,0,-p.Y);
        private static Quaternion Rotation(System.Numerics.Quaternion q) => new Quaternion(q.X,q.Y,q.Z,q.W);
        internal void ChangeCamera() { CameraMode=(CameraMode+1)%3; cut=true; }
        internal void Orbit(float dx,float dy,float zoom)
        {
            angle=Mathf.Repeat(angle+dx,360);
            elevation=Mathf.Clamp(elevation+dy,10,78);
            distance=Mathf.Clamp(distance+zoom,6,42);
        }
        internal Point Direction(Vector2 v)
        {
            Vector3 right=lens.transform.localRotation*Vector3.right;
            return new Point(right.x*v.x-right.z*v.y,-right.z*v.x-right.x*v.y);
        }

        private void Frame(Vector3 ball,Vector3 player,float dt)
        {
            Vector3 eye, target;
            float fov;
            if (CameraMode==1)
            {
                Vector3 heading=World(game.Players[game.Controlled].Heading);
                eye=player-heading*5.7f+Vector3.up*3.1f;
                target=player+heading*3.6f+Vector3.up*1.05f+Vector3.ClampMagnitude(ball-player,5)*.36f;
                fov=62;
            }
            else if (CameraMode==2)
            {
                target=ball;
                eye=target+Quaternion.Euler(elevation,angle,0)*Vector3.back*distance;
                fov=47;
            }
            else
            {
                float scale=Mathf.Lerp(.81f,1.22f,Mathf.InverseLerp(20,65,game.Field.Width));
                float separation=Mathf.Min(1,Vector3.Distance(player,ball)/26f);
                // In a position exercise the ball may be a full pitch away.
                // Keep the learner visible and show distant play on the radar.
                target=game.Weekly==null ? ball+Vector3.ClampMagnitude(player-ball,7)*.23f :
                    player+Vector3.ClampMagnitude(ball-player,16)*.44f;
                target.y=.68f+ball.y*.42f;
                eye=target+new Vector3(0,14,-20)*scale;
                fov=42+7*separation+Mathf.Min(4,ball.y);
            }
            float t=cut || (focus-target).sqrMagnitude>625 ? 1 : 1-Mathf.Exp(-8*dt);
            focus=Vector3.Lerp(focus,target,t);
            lens.transform.localPosition=Vector3.Lerp(lens.transform.localPosition,eye,t);
            lens.transform.localRotation=Quaternion.LookRotation(focus-lens.transform.localPosition);
            lens.fieldOfView=Mathf.Lerp(lens.fieldOfView,fov,t);
            cut=false;
            stadium.Draw(lens,true);
        }

        internal void Draw(float dt)
        {
            float t=game.Blend;
            var light=new StadiumLight(conditions,Mathf.Max(0,game.Tick-1+t)*Pitch.Step);
            var key=new Vector4(light.Key.X,light.Key.Y,light.Key.Z,light.Key.W);
            var air=new Vector4(light.Air.X,light.Air.Y,light.Air.Z,light.Air.W);
            material.SetVector(Key,key);
            material.SetVector(Air,air);
            team.Illuminate(Key,key,Air,air);
            var ball=Vector3.Lerp(World(game.LastBall),World(game.Ball),t)+Vector3.up*Mathf.Lerp(game.LastHeight,game.Height,t);
            football.localPosition=ball;
            football.localRotation=Rotation(game.SpinAt(t));
            material.SetVector(BallCentre,football.position);
            Vector3 At(FormatPlayer p) => Vector3.Lerp(World(p.Previous),World(p.Position),t);
            Vector3 controlled=At(game.Players[game.Controlled]);
            Frame(ball,controlled,dt);
            GeometryUtility.CalculateFrustumPlanes(lens,planes);
            foreach (var actor in game.Players)
            {
                Vector3 at=At(actor);
                var box=new Bounds(pitch.TransformPoint(at+Vector3.up),new Vector3(4.5f,4,4.5f));
                team.MatchActor(actor,at,t,GeometryUtility.TestPlanesAABB(planes,box));
            }
            shape.Clear();
            shape.Hoop(controlled+Vector3.up*.027f,.52f,.61f,Ground.Lime);
            shape.Write(markers);
            shape.Clear();
            team.Shadows(shape,pitch,light,budget);
            float altitude=Mathf.Max(0,ball.y-Pitch.Radius);
            float radius=.144f+altitude*.076f;
            Vector3 cast=ball+new Vector3(light.Cast.X,0,light.Cast.Y)*ball.y;
            shape.Contact(cast,radius*1.38f,radius*1.19f,.73f*light.Air.W/(1+altitude*.87f));
            shape.Contact(ball,.14f,.125f,.66f*Mathf.Clamp01(1-altitude*3));
            shape.Write(contacts);
        }
    }
}
