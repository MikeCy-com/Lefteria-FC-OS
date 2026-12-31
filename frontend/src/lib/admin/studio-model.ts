import * as T from 'three';
import {dims,type Material} from './playerx-studio.ts';

// One optional on-demand WebGL frame. No simulator loop, assets, controls or network requests.
export function draw(canvas:HTMLCanvasElement,m:Material,angle:number){
  const renderer=new T.WebGLRenderer({canvas,antialias:true,alpha:false});
  renderer.setSize(1200,800,false);
  const scene=new T.Scene(),camera=new T.OrthographicCamera(-1,1,1,-1,.1,600);
  scene.background=new T.Color(0x0b1614);
  const [length,width]=dims[m.size],yaw=angle*Math.PI/180;
  camera.position.set(125*Math.sin(yaw),115,125*Math.cos(yaw));
  camera.lookAt(0,0,0);camera.updateMatrixWorld();
  const corners=[-1,1].flatMap(a=>[-1,1].map(b=>new T.Vector3(a*(length/2+2),0,b*(width/2+2)).applyMatrix4(camera.matrixWorldInverse)));
  const radius=Math.max(...corners.map(p=>Math.max(Math.abs(p.x)/1.5,Math.abs(p.y))))*1.03;
  camera.left=-radius*1.5;camera.right=radius*1.5;camera.top=radius;camera.bottom=-radius;camera.updateProjectionMatrix();
  scene.add(new T.HemisphereLight(0xfffaff,0x829eaa,1.8));
  const sun=new T.DirectionalLight(0xfff8ea,2.1);sun.position.set(-20,25,18);scene.add(sun);
  const mats=new Map<number,T.MeshStandardMaterial>();
  function add(shape:T.BufferGeometry,x:number,y:number,z:number,color:number){
    let mat=mats.get(color);
    if(!mat){mat=new T.MeshStandardMaterial({color,roughness:.8});mats.set(color,mat);}
    const mesh=new T.Mesh(shape,mat);mesh.position.set(x,y,z);scene.add(mesh);return mesh;
  }
  const box=(x:number,y:number,z:number,w:number,h:number,d:number,c=0xeafdfa)=>add(new T.BoxGeometry(w,h,d),x,y,z,c);
  for(let i=0;i<10;i++)box((i-4.5)*length/10,-.1,0,length/10,.2,width,i%2?0x23704e:0x1d6247);
  const stroke=Math.max(.08,length/550),goal=m.size===11?7.32:m.size===5?3:5,height=m.size===11?2.44:2;
  for(const s of [-1,1]){
    const x=s*length/2,d=length*.16;
    box(0,.01,s*width/2,length,.02,stroke);
    box(x,.01,0,stroke,.02,width);
    box(x-s*d,.01,0,stroke,.02,width*.6);
    box(x, height,0,.18,.18,goal);
    for(const dir of [-1,1]){
      box(x-s*d/2,.01,dir*width*.3,d,.02,stroke);
      box(x,height/2,dir*goal/2,.18,height,.18);
    }
  }
  box(0,.01,0,stroke,.02,width);
  add(new T.TorusGeometry(width*.14,stroke/2,8,64),0,.02,0,0xefffff).rotation.x=Math.PI/2;
  const scale=Math.max(1.35,length/34);
  for(const [i,p] of m.players.entries()){
    const x=(p.x/100-.5)*length,z=(p.y/100-.5)*width;
    const c=i===m.controlled?0x5eff1c:i<m.size?0xe12c3c:0x1974ee;
    const side=i<m.size?1:-1;
    const player=new T.Group();player.position.set(x,0,z);player.scale.setScalar(scale);scene.add(player);
    function piece(g:T.BufferGeometry,x:number,y:number,z:number,color:number){
      const o=add(g,x,y,z,color);player.add(o);return o;
    }
    const skin=0xc38760,kit=0x18202d;
    piece(new T.CylinderGeometry(.31,.22,.69,12),0,1.18,0,c);
    piece(new T.SphereGeometry(.22,14,10),side*.03,1.74,0,skin);
    piece(new T.SphereGeometry(.215,14,8),-.04*side,1.83,0,0x221b18).scale.y=.75;
    for(const f of [-1,1]){
      piece(new T.CapsuleGeometry(.103,.49,4,8),f*.065,.43,f*.155,kit).rotation.z=f*.19;
      piece(new T.CapsuleGeometry(.085,.38,4,8),0,1.22,f*.34,skin).rotation.x=-f*.31;
      piece(new T.BoxGeometry(.37,.13,.16),f*.12+side*.04,.085,f*.16,0xeef4ef);
    }
    if(i===m.controlled)piece(new T.TorusGeometry(.87,.094,8,32),0,.06,0,0x51ff17).rotation.x=Math.PI/2;
    if(i===m.owner){
      piece(new T.SphereGeometry(.245,16,12),.57*side,.245,.24,0xffffff);
      piece(new T.ConeGeometry(.29,.48,5),0,2.52,0,0xfffcde).rotation.z=Math.PI;
    }
  }
  function clean(){
    scene.traverse(o=>{if(o instanceof T.Mesh)o.geometry.dispose();});
    mats.forEach(m=>m.dispose());renderer.dispose();
  }
  try{renderer.render(scene,camera);}catch(e){clean();throw e;}
  return clean;
}

