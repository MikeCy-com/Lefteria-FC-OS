"""Reproduce PlayerX's anonymous surface fields. See ThirdParty/Scan.md."""
import argparse
import numpy as np
from pathlib import Path
import zlib,struct,hashlib
def arrays(file):
    b=file.read_bytes()
    assert hashlib.sha256(b).hexdigest()=="88fb05d9917f020e41c629a4a06b4969d145dad50846b0e5319fc0755e7dbf8b"
    def nodes(i,end):
        while i+13<=end:
            stop,count,size,n=struct.unpack_from("<IIIB",b,i)
            if stop==0:break
            key=b[i+13:i+13+n].decode()
            ptr=i+13+n
            if count==1 and b[ptr] in b"dif":
                items,enc,length=struct.unpack_from("<III",b,ptr+1)
                raw=b[ptr+13:ptr+13+length]
                arr=np.frombuffer(zlib.decompress(raw) if enc else raw, {"i":"<i4","d":"<f8","f":"<f4"}[chr(b[ptr])])
                assert len(arr)==items
                yield key,arr
            yield from nodes(ptr+size,stop)
            i=stop
    return dict(nodes(27,len(b)))
from scipy.ndimage import gaussian_filter, map_coordinates, distance_transform_edt

def front(path):
    data=arrays(path)
    vertices=data["Vertices"].reshape((-1,3)).copy()
    faces=data["PolygonVertexIndex"].reshape((-1,4)).copy()
    assert vertices.shape==(8844,3) and np.all(faces[:,3]<0)
    faces[:,3]=~faces[:,3]
    grid=np.full((860,921),-np.inf)
    vertices[:,:2]=vertices[:,:2]*1000+[450,0]
    for tri in (faces[:,(0,1,2)],faces[:,(2,3,0)]):
        for a,b,c in vertices[tri]:
            # Frontmost valid triangle wins. No UVs, pixels or raw topology are exported.
            u,v=b-a,c-a
            det=u[0]*v[1]-u[1]*v[0]
            if abs(det)<1e-8:continue
            i,j=np.floor(np.minimum(np.minimum(a,b),c)[:2]).astype(int)
            k,l=np.ceil(np.maximum(np.maximum(a,b),c)[:2]).astype(int)
            y,x=np.ogrid[j:l+1,i:k+1]
            s=((x-a[0])*v[1]-(y-a[1])*v[0])/det
            t=((y-a[1])*u[0]-(x-a[0])*u[1])/det
            z=a[2]+s*u[2]+t*v[2]
            target=grid[j:l+1,i:k+1]
            np.maximum(target,np.where((s>=0)&(t>=0)&(s+t<=1),z,-np.inf),out=target)
    index=distance_transform_edt(~np.isfinite(grid),return_distances=False,return_indices=True)
    return grid[tuple(index)]


def fields(path):
    z=front(path)
    def sample(rows,cols,soft,wide,scale):
        # Remove pose, broad head shape and sub-vertex irregularities. Keep
        # only relief, averaged across both sides of the face or upper torso.
        narrow=gaussian_filter(z,soft)
        band=narrow-gaussian_filter(z,wide)
        y,x=np.meshgrid(rows,cols,indexing="ij")
        a=map_coordinates(band,(y,452+x),order=1)
        b=map_coordinates(band,(y,452-x),order=1)
        return np.rint(120*np.tanh((a+b)*.5*scale)).astype(int)
    # Register the chin, lips, nose, eyes and brow on the practice bind pose.
    y=np.interp(np.arange(97)*.002+1.522,[1.522,1.5695,1.602,1.6365,1.659,1.714],
                [377,453,540,601,649,746])
    face=sample(y,np.arange(35)*3.94,3.8,20,58)
    torso=sample(np.linspace(24,178,30),np.arange(42)*7.4,6,32,55)
    return face,torso


def export(path):
    lines=["// Generated with Tools/bake_scan.py. See ThirdParty/Scan.md for CC BY attribution.",
           "namespace PlayerX.Practice","{","    internal static partial class ScanRelief","    {"]
    for name,field in zip(("Face","Clavicle"),fields(path)):
        lines.append(f"        private static readonly sbyte[] {name} = {{")
        for row in field:
            lines.append("            "+", ".join(map(str,row))+",")
        lines.append("        };")
    return "\n".join(lines+["    }","}",""])


if __name__ == "__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("head",type=Path)
    parser.add_argument("--check",action="store_true")
    args=parser.parse_args()
    out=Path(__file__).resolve().parents[1]/"Assets/PlayerX/Runtime/ScanRelief.Samples.cs"
    value=export(args.head)
    if args.check:
        if out.read_text()!=value:
            raise SystemExit("Surface fields differ")
        print("Verified 3,395 face and 1,260 upper torso samples from the pinned 8,844-point scan")
    else:
        out.write_text(value)
