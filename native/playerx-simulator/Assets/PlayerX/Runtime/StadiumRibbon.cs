using System.Collections.Generic;
using System.Text;
using PlayerX.Simulation;
using UnityEngine;
using UnityEngine.Networking;

namespace PlayerX.Practice
{
    // One world-space mesh for all four sides. The display has no hit targets,
    // personalized content, tracking, browser, third-party URLs or player IDs.
    internal sealed class StadiumRibbon : System.IDisposable
    {
        private const string Source="https://playerx.lefteriafc.cy/playerx?boards=1";
        private const int Size=54;
        private readonly SignRotation rotation=new SignRotation();
        private readonly Material material;
        private readonly Mesh mesh;
        private readonly Font font;
        private readonly Vector3 centre;
        private readonly float x,z;
        private readonly List<Vector3> points=new List<Vector3>();
        private readonly List<Vector4> uv=new List<Vector4>();
        private readonly List<Vector3> normals=new List<Vector3>();
        private readonly List<int> indices=new List<int>();
        private StadiumCard drawn;
        private UnityWebRequest request;
        private SmallPayload payload;
        private double sent,next;
        private float transition=-1;
        private bool dirty=true;
        private static readonly int Shift=Shader.PropertyToID("_Shift"), Fade=Shader.PropertyToID("_Fade");

        internal StadiumRibbon(Transform parent, ViewAssets assets, Vector3 centre, float length, float width)
        {
            this.centre=centre;
            x=length*.5f+2.82f;
            z=width*.5f+2.30f;
            material=assets.Keep(new Material(Resources.Load<Shader>("PlayerXLed")));
            font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            mesh=ModernStadium.Layer(parent,assets,material,"PlayerX perimeter LED",out _);
            mesh.MarkDynamic();
            Font.textureRebuilt+=Changed;
        }

        private void Changed(Font rebuilt) { if(rebuilt==font)dirty=true; }

        private sealed class SmallPayload : DownloadHandlerScript
        {
            private readonly byte[] bytes=new byte[4096];
            private int count;
            protected override bool ReceiveData(byte[] data,int length)
            {
                if(data==null || length<0 || length>bytes.Length-count)return false;
                System.Buffer.BlockCopy(data,0,bytes,count,length);
                count+=length;
                return true;
            }
            public string Body()=>new UTF8Encoding(false,true).GetString(bytes,0,count);
        }

        private void Poll(double now)
        {
            if(request==null && now<next)return;
            try
            {
                if(request==null)
                {
                    sent=now;next=now+30;
                    payload=new SmallPayload();
                    request=new UnityWebRequest(Source,"GET",payload,null){timeout=4,redirectLimit=0};
                    request.SetRequestHeader("Accept","application/json");
                    request.SendWebRequest();
                    return;
                }
                if(!request.isDone && now-sent<5)return;
                StadiumFeed feed=null;
                if(request.isDone && request.result==UnityWebRequest.Result.Success && request.responseCode==200 &&
                   request.GetResponseHeader("Content-Type")?.StartsWith("application/json",System.StringComparison.OrdinalIgnoreCase)==true)
                    feed=JsonUtility.FromJson<StadiumFeed>(payload.Body());
                rotation.Replace(feed,sent);
            }
            catch(System.Exception){rotation.Replace(null,now);}
            request?.Dispose();request=null;payload=null;
        }

        public void Draw(bool animate)
        {
            double now=Time.realtimeSinceStartupAsDouble;
            // Captures, automated Play Mode checks and Editor previews stay offline.
            if(!Application.isEditor && Application.isPlaying && Application.isFocused && animate)Poll(now);
            rotation.Advance(now,animate?Time.unscaledDeltaTime:0);
            if(dirty || drawn!=rotation.Card)Rebuild(rotation.Card);
            float progress=rotation.Transition;
            if(progress==transition)return;
            transition=progress;
            material.SetFloat(Shift,rotation.Effect=="slide"?progress:0);
            material.SetFloat(Fade,rotation.Effect=="fade"?1-progress:1);
        }

        private void Rebuild(StadiumCard card)
        {
            font.RequestCharactersInTexture(card.text,Size,FontStyle.Bold);
            material.mainTexture=font.material.mainTexture;
            material.SetColor("_Ink",card.theme=="gold"?new Color32(255,206,70,255):
                card.theme=="lime"?new Color32(182,250,97,255):new Color32(244,248,255,255));
            points.Clear();uv.Clear();normals.Clear();indices.Clear();
            float advance=0;
            foreach(char ch in card.text)
                if(font.GetCharacterInfo(ch,out var info,Size,FontStyle.Bold))advance+=info.advance;
            void Edge(Vector3 inward,float distance,float length)
            {
                Vector3 right=Vector3.Cross(inward,Vector3.up);
                Vector3 start=centre-inward*distance-right*length*.5f;
                int count=Mathf.Max(1,Mathf.RoundToInt(length/7.6f));
                float span=length/count, scale=Mathf.Min(.011f,(span-.5f)/Mathf.Max(1,advance));
                void V(float along,float height,Vector2 atlas,float local,float glyph)
                {
                    points.Add(start+right*along+Vector3.up*height+inward*(glyph*.016f));
                    normals.Add(inward);
                    uv.Add(new Vector4(atlas.x,atlas.y,local,glyph*span));
                }
                void Face()
                {
                    int i=points.Count-4;
                    indices.Add(i);indices.Add(i+1);indices.Add(i+2);
                    indices.Add(i);indices.Add(i+2);indices.Add(i+3);
                }
                V(0,.055f,Vector2.zero,0,0);V(length,.055f,Vector2.zero,0,0);
                V(length,.93f,Vector2.zero,0,0);V(0,.93f,Vector2.zero,0,0);
                Face();
                for(int panel=0;panel<count;panel++)
                {
                    float cursor=(span-advance*scale)*.5f;
                    foreach(char ch in card.text)
                    {
                        if(!font.GetCharacterInfo(ch,out var info,Size,FontStyle.Bold))continue;
                        float left=cursor+info.minX*scale, r=cursor+info.maxX*scale;
                        float bottom=.49f+(info.minY-18)*scale,top=.49f+(info.maxY-18)*scale;
                        float offset=panel*span;
                        if(r>left)
                        {
                            V(offset+left,bottom,info.uvBottomLeft,left/span,1);
                            V(offset+r,bottom,info.uvBottomRight,r/span,1);
                            V(offset+r,top,info.uvTopRight,r/span,1);
                            V(offset+left,top,info.uvTopLeft,left/span,1);
                            Face();
                        }
                        cursor+=info.advance*scale;
                    }
                }
            }
            Edge(Vector3.forward,z,2*x);Edge(Vector3.back,z,2*x);
            Edge(Vector3.right,x,2*z);Edge(Vector3.left,x,2*z);
            mesh.Clear();
            mesh.SetVertices(points);mesh.SetNormals(normals);mesh.SetUVs(0,uv);mesh.SetTriangles(indices,0);
            drawn=card;dirty=false;
        }

        public void Dispose()
        {
            Font.textureRebuilt-=Changed;
            request?.Dispose();
            request=null;
        }
    }
}
