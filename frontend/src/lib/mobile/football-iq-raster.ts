/** Software presentation of the same two rig levels used on the 3D pitch.
 * Distances in the shared depth surface are positive metres along camera -Z. */
import * as THREE from 'three';
import type {FootballAthlete} from './football-iq-athlete.ts';

type Atlas={data:Uint8Array|Uint8ClampedArray;width:number;height:number};
type Maps={version:number;normal:Atlas|null;small:Atlas|null};
const white:Atlas={data:new Uint8Array([255,255,255,255]),width:1,height:1};

// Read authored maps once, including a lower-resolution filter for distant
// shirts. A late crest or skin decode increments Texture.version.
function readMap(map:THREE.Texture):Maps{
  const result:Maps={version:map.version,normal:null,small:null};
  try{
    const source=map.image as HTMLCanvasElement&{data?:Uint8Array};
    if(!source?.width||!source.height)return result;
    if(source.data&&source.data.length===source.width*source.height*4){
      result.normal=result.small={data:source.data,width:source.width,height:source.height};
    }else{
      const canvas=document.createElement('canvas');
      const ctx=canvas.getContext('2d',{willReadFrequently:true});
      if(!ctx)return result;
      const filtered=(limit:number)=>{
        const scale=Math.min(1,limit/Math.max(source.width,source.height));
        canvas.width=Math.max(1,Math.round(source.width*scale));
        canvas.height=Math.max(1,Math.round(source.height*scale));
        ctx.drawImage(source,0,0,canvas.width,canvas.height);
        return ctx.getImageData(0,0,canvas.width,canvas.height);
      };
      result.normal=filtered(512);
      result.small=filtered(96);
      canvas.width=canvas.height=1;
    }
  }catch{/* An unavailable image does not prevent rendering the fallback kit. */}
  return result;
}

// Each shirt number has fixed morph weights. Cache the unskeletized body,
// leaving its bone transforms live for every sample and every camera.
function fittedPositions(mesh:THREE.SkinnedMesh){
  const count=mesh.geometry.attributes.position.count;
  const data=new Float32Array(count*3),point=new THREE.Vector3();
  // Read morphs through a plain Mesh. Calling the base method on a
  // SkinnedMesh can dispatch back to its animated vertex attributes,
  // baking the first pose into the cache before the live bone pass.
  const fitted=new THREE.Mesh(mesh.geometry,mesh.material);
  fitted.morphTargetInfluences=mesh.morphTargetInfluences;
  for(let i=0;i<count;i++){
    fitted.getVertexPosition(i,point);
    point.toArray(data,i*3);
  }
  return data;
}

function buffers(n:number){
  const array=()=>new Float32Array(n+2);
  return {x:array(),y:array(),z:array(),sx:array(),sy:array(),u:array(),v:array(),
    light:array(),glint:array(),inverse:array(),clip:new Uint8Array(n+2)};
}

export function createPlayerRaster(){
  const maps=new WeakMap<THREE.Texture,Maps>(),bodies=new WeakMap<THREE.SkinnedMesh,Float32Array>();
  const frustum=new THREE.Frustum(),sphere=new THREE.Sphere();
  const view=new THREE.Matrix4(),bone=new THREE.Matrix4(),sun=new THREE.Vector3(),tint=new THREE.Color();
  let bones=new Float32Array(0),pool=buffers(0);
  const corners=new Int32Array(4);

  return function drawPlayer(model:FootballAthlete,camera:THREE.PerspectiveCamera,target:ImageData,depth:Float32Array,nearDetail=false){
    if(!model.group.visible)return;
    const mesh=nearDetail?model.mesh:model.distantMesh,geometry=mesh.geometry,index=geometry.index?.array;
    if(!index)return;
    camera.updateMatrixWorld();
    model.group.updateMatrixWorld(true);
    const projection=camera.projectionMatrix,worldToEye=camera.matrixWorldInverse;
    frustum.setFromProjectionMatrix(view.multiplyMatrices(projection,worldToEye));
    if(mesh.boundingSphere){
      sphere.copy(mesh.boundingSphere).applyMatrix4(mesh.matrixWorld);
      if(!frustum.intersectsSphere(sphere))return;
    }else sphere.center.setFromMatrixPosition(mesh.matrixWorld);
    const {width,height,data}=target,{near,far}=camera;
    const e=projection.elements,ox=width*.5*(1-e[8]),oy=height*.5*(1+e[9]);
    const fx=e[0]*width*.5,fy=e[5]*height*.5;
    const distant=-sphere.center.applyMatrix4(worldToEye).z>fy*1.8/210;
    const attributes=geometry.attributes,count=attributes.position.count;
    const normal=attributes.normal.array,uv=attributes.uv.array,ao=attributes.color;
    const weights=attributes.skinWeight.array,indices=attributes.skinIndex.array;
    let rest=bodies.get(mesh);
    if(!rest){rest=fittedPositions(mesh);bodies.set(mesh,rest);}
    if(pool.x.length<count+2)pool=buffers(count);
    const {x,y,z,sx,sy,u,v,light,glint,inverse,clip}=pool;
    const skeleton=mesh.skeleton;
    skeleton.update();
    if(bones.length<skeleton.bones.length*16)bones=new Float32Array(skeleton.bones.length*16);
    view.multiplyMatrices(worldToEye,mesh.matrixWorld).multiply(mesh.bindMatrixInverse);
    for(let i=0;i<skeleton.bones.length;i++){
      bone.fromArray(skeleton.boneMatrices!,16*i).premultiply(view).multiply(mesh.bindMatrix);
      bone.toArray(bones,16*i);
    }
    sun.set(-.42,.82,.39).transformDirection(worldToEye);
    function project(i:number){
      const inv=inverse[i]=1/z[i];
      sx[i]=ox+fx*x[i]*inv;sy[i]=oy-fy*y[i]*inv;
    }
    for(let i=0;i<count;i++){
      const n=i*3,rx=rest[n],ry=rest[n+1],rz=rest[n+2];
      const nx=normal[n],ny=normal[n+1],nz=normal[n+2];
      let a=0,b=0,c=0,l=0,m=0,h=0;
      for(let j=4*i;j<4*i+4;j++){
        const w=weights[j];
        if(!w)continue;
        const k=16*indices[j];
        a+=w*(bones[k]*rx+bones[k+4]*ry+bones[k+8]*rz+bones[k+12]);
        b+=w*(bones[k+1]*rx+bones[k+5]*ry+bones[k+9]*rz+bones[k+13]);
        c-=w*(bones[k+2]*rx+bones[k+6]*ry+bones[k+10]*rz+bones[k+14]);
        l+=w*(bones[k]*nx+bones[k+4]*ny+bones[k+8]*nz);
        m+=w*(bones[k+1]*nx+bones[k+5]*ny+bones[k+9]*nz);
        h+=w*(bones[k+2]*nx+bones[k+6]*ny+bones[k+10]*nz);
      }
      x[i]=a;y[i]=b;z[i]=c;u[i]=uv[i*2];v[i]=uv[i*2+1];
      const norm=1/Math.sqrt(l*l+m*m+h*h||1);
      const key=(sun.x*l+sun.y*m+sun.z*h)*norm;
      const facing=Math.max(0,h*norm),edge=1-facing;
      // Original vertex occlusion is linear. Atlas channels are already in
      // display space, so light and ambient occlusion use a square-root curve.
      const shade=ao?ao.getX(i):1;
      light[i]=Math.sqrt(shade*(.38+.16*facing+.12*key+.63*Math.max(0,key)));
      glint[i]=shade*(2+edge*edge*(5+14*Math.max(0,key)));
      if(c<near){clip[i]=1;continue;}
      project(i);
      clip[i]=(c>far?2:0)|(sx[i]<0?4:sx[i]>=width?8:0)|(sy[i]<0?16:sy[i]>=height?32:0);
    }

    let atlas=white,flip=false,repeatU=false,repeatV=false,alpha=0;
    let red=1,green=1,blue=1,double=false;
    function triangle(i:number,j:number,k:number){
      const ax=sx[i],ay=sy[i],bx=sx[j],by=sy[j],cx=sx[k],cy=sy[k];
      const area=(bx-ax)*(cy-ay)-(by-ay)*(cx-ax);
      if(!area||(!double&&area>0))return;
      const left=Math.max(0,Math.ceil(Math.min(ax,bx,cx)-.5)),right=Math.min(width-1,Math.floor(Math.max(ax,bx,cx)-.5));
      if(left>right)return;
      const top=Math.max(0,Math.ceil(Math.min(ay,by,cy)-.5)),bottom=Math.min(height-1,Math.floor(Math.max(ay,by,cy)-.5));
      if(top>bottom)return;
      const adx=(by-cy)/area,ady=(cx-bx)/area,bdx=(cy-ay)/area,bdy=(ax-cx)/area;
      let a0=(left+.5-cx)*adx+(top+.5-cy)*ady,b0=(left+.5-cx)*bdx+(top+.5-cy)*bdy;
      const tex=atlas.data,tw=atlas.width,th=atlas.height;
      for(let row=top;row<=bottom;row++,a0+=ady,b0+=bdy){
        let a=a0,b=b0,pixel=row*width+left;
        for(let col=left;col<=right;col++,a+=adx,b+=bdx,pixel++){
          const c=1-a-b;
          if(a<0||b<0||c<0)continue;
          const wa=a*inverse[i],wb=b*inverse[j],wc=c*inverse[k];
          const d=Math.fround(1/(wa+wb+wc));
          if(d>=depth[pixel]||d>far)continue;
          let s=(wa*u[i]+wb*u[j]+wc*u[k])*d,t=(wa*v[i]+wb*v[j]+wc*v[k])*d;
          if(repeatU)s-=Math.floor(s);
          if(repeatV)t-=Math.floor(t);
          if(flip)t=1-t;
          const source=4*(Math.min(th-1,Math.max(0,t*th|0))*tw+Math.min(tw-1,Math.max(0,s*tw|0)));
          if(tex[source+3]<alpha)continue;
          const value=d*(wa*light[i]+wb*light[j]+wc*light[k]);
          const rim=d*(wa*glint[i]+wb*glint[j]+wc*glint[k]);
          const dest=pixel*4;
          data[dest]=red*tex[source]*value+rim;
          data[dest+1]=green*tex[source+1]*value+rim;
          data[dest+2]=blue*tex[source+2]*value+rim;
          data[dest+3]=255;
          depth[pixel]=d;
        }
      }
    }

    // Only edges crossing the near plane need extra vertices. The screen
    // rectangle is clipped in the triangle scan and far distance per pixel.
    function cut(a:number,b:number,c:number){
      let n=0,next=count;
      for(let j=0;j<3;j++){
        if((clip[a]&1)===0)corners[n++]=a;
        if((clip[a]^clip[b])&1){
          const t=(near-z[a])/(z[b]-z[a]),i=next++;
          x[i]=x[a]+(x[b]-x[a])*t;y[i]=y[a]+(y[b]-y[a])*t;z[i]=near;
          u[i]=u[a]+(u[b]-u[a])*t;v[i]=v[a]+(v[b]-v[a])*t;
          light[i]=light[a]+(light[b]-light[a])*t;glint[i]=glint[a]+(glint[b]-glint[a])*t;
          project(i);corners[n++]=i;
        }
        const previous=a;a=b;b=c;c=previous;
      }
      triangle(corners[0],corners[1],corners[2]);
      if(n===4)triangle(corners[0],corners[2],corners[3]);
    }

    for(const group of geometry.groups){
      const slot=group.materialIndex??0;
      const material=(Array.isArray(mesh.material)?mesh.material[slot]:mesh.material) as THREE.MeshStandardMaterial;
      if(!material?.visible)continue;
      double=material.side===THREE.DoubleSide;
      tint.copy(material.color).convertLinearToSRGB();
      const map=material.map;
      atlas=white;alpha=255*material.alphaTest;
      if(map){
        let cached=maps.get(map);
        if(!cached||cached.version!==map.version){cached=readMap(map);maps.set(map,cached);}
        const image=distant?cached.small:cached.normal;
        if(image)atlas=image;
        else{
          const jersey=model.identity.kit==='home'?0xf6c231:model.identity.kit==='away'?0xc72741:0x10aa91;
          const fallback=[0xbd886a,0xbd886a,jersey,jersey,0x14191f,jersey,0x34251a,0xf6f7f1,0x151821,0x645340];
          tint.setHex(fallback[slot]).convertLinearToSRGB();
        }
      }
      red=tint.r;green=tint.g;blue=tint.b;
      repeatU=map?.wrapS===THREE.RepeatWrapping;repeatV=map?.wrapT===THREE.RepeatWrapping;
      flip=!!map?.flipY;
      for(let n=group.start;n<group.start+group.count;n+=3){
        const a=index[n],b=index[n+1],c=index[n+2];
        if(clip[a]&clip[b]&clip[c])continue;
        if((clip[a]|clip[b]|clip[c])&1)cut(a,b,c);
        else triangle(a,b,c);
      }
    }
  };
}
