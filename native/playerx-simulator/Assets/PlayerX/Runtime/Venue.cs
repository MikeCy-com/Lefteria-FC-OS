using System.Collections.Generic;
using PlayerX.Simulation;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlayerX.Practice
{
    // Every stand has a separate canopy. Match cameras use final transforms,
    // including the orthographic TV camera, low replays and close-up captures.
    internal sealed class ModernStadium : System.IDisposable
    {
        private readonly List<MeshRenderer> sectors = new List<MeshRenderer>(20);
        private readonly Vector3 centre;
        private readonly float x, z;
        private readonly StadiumRibbon signs;

        public ModernStadium(Transform parent, ViewAssets assets, Material material,
                             Vector3 centre, float length, float width)
        {
            this.centre=centre;
            x=length*.5f+.25f;
            z=width*.5f+.25f;
            float q=Mathf.Clamp(length/105,.60f,1);
            var pack=Resources.Load<TextAsset>("ModernStand");
            VenueData.Read(pack.bytes,(side,roof,xyz,rgb)=>{
                string name=(roof?"Canopy ":"Stand ")+side;
                var mesh=Layer(parent,assets,material,name,out var renderer);
                var points=new Vector3[xyz.Length/3];
                var colours=new Color32[points.Length];
                var faces=new int[points.Length/4*6];
                for (int k=0;k<points.Length;k++)
                {
                    points[k]=centre+new Vector3(
                        VenueData.Span(xyz[3*k],58.04f,length*.5f+5.54f,q),
                        xyz[3*k+1]*.01f*q,
                        VenueData.Span(xyz[3*k+2],38.70f,width*.5f+4.70f,q));
                    int i=(k/4)*3;
                    colours[k]=new Color32(rgb[i],rgb[i+1],rgb[i+2],255);
                }
                for (int i=0,k=0;i<faces.Length;i+=6,k+=4)
                {
                    faces[i]=faces[i+5]=k; faces[i+1]=k+1;
                    faces[i+2]=faces[i+3]=k+2; faces[i+4]=k+3;
                }
                mesh.vertices=points;
                mesh.colors32=colours;
                mesh.triangles=faces;
                mesh.UploadMeshData(true);
                sectors.Add(renderer);
            });

            // Existing sky shader follows the selected light and replay time.
            var sky=new Geometry();
            const float size=119;
            var top=centre+Vector3.up*74;
            for(int i=0;i<4;i++)
            {
                Vector3 n=i==0?Vector3.forward:i==1?Vector3.right:i==2?Vector3.back:Vector3.left;
                var right=Vector3.Cross(n,Vector3.up);
                var a=centre-n*size-right*size-Vector3.up;
                var b=a+right*2*size;
                sky.Quad(a,b,b+Vector3.up*75,a+Vector3.up*75,0xffffff,1,Geometry.Sky);
                sky.Quad(a+Vector3.up*75,b+Vector3.up*75,top,top,0xffffff,1,Geometry.Sky);
            }
            var dome=Layer(parent,assets,material,"Stadium sky",out _);
            sky.Write(dome);
            dome.UploadMeshData(true);
            signs=new StadiumRibbon(parent,assets,centre,length,width);
        }

        public static Mesh Layer(Transform parent, ViewAssets assets, Material material,
                                 string name, out MeshRenderer renderer)
        {
            var o=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            o.transform.SetParent(parent,false);
            renderer=o.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            var mesh=assets.Keep(new Mesh{name=name});
            o.GetComponent<MeshFilter>().sharedMesh=mesh;
            return mesh;
        }

        public void Draw(Camera camera,bool animate)
        {
            Vector3 eye=camera.transform.position-centre;
            // Parallel projection sweeps every point of the pitch towards
            // the eye by the same vector, including the near corner flags.
            Vector3 travel=camera.orthographic?-camera.transform.forward*camera.farClipPlane:eye;
            float pad=camera.orthographic?1:0;
            Vector3 lo=Vector3.Min(new Vector3(-x,-.1f,-z),travel-new Vector3(x,.1f,z)*pad);
            Vector3 hi=Vector3.Max(new Vector3(x,3,z),travel+new Vector3(x,3,z)*pad);
            for (int i=0;i<sectors.Count;i++)
            {
                var renderer=sectors[i];
                var bounds=renderer.bounds;
                var min=bounds.min-centre;
                var max=bounds.max-centre;
                bool clear=max.x<lo.x || max.y<lo.y || max.z<lo.z || min.x>hi.x || min.y>hi.y || min.z>hi.z;
                if(renderer.enabled!=clear)renderer.enabled=clear;
            }
            signs.Draw(animate);
        }

        public void RefreshStillSigns() => signs.Draw(false);
        public void Dispose()=>signs.Dispose();
    }
}
