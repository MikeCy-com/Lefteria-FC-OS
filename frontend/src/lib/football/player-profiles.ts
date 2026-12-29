import {BufferAttribute,type BufferGeometry,type SkinnedMesh} from 'three';

export function ease(low:number,high:number,value:number){
  const t=Math.max(0,Math.min(1,(value-low)/(high-low)));
  return t*t*(3-2*t);
}

// The two haircuts and the athletic build are absolute targets on the existing
// indexed mesh. They are shared once per detail level, including by shadows.
// Three applies the weights in bind space, before the head and limbs rotate.
export function playerProfiles(geometry:BufferGeometry,slots:Uint8Array){
  const base=geometry.getAttribute('position');
  function copy(name:string){
    const target=new BufferAttribute(new Float32Array(base.array),3);
    target.name=name;
    return target;
  }
  const swept=copy('swept'),coils=copy('coils'),strong=copy('strong');
  for(let i=0;i<base.count;i++){
    const slot=slots[i],x=base.getX(i),y=base.getY(i),z=base.getZ(i);
    if(slot===6){
      // Leave the forehead, temples and nape attached. Shape the crown into
      // either a swept-up forelock or a denser, irregular high taper.
      const front=ease(.03,.143,z);
      const crown=ease(1.63+.055*front,1.725,y);
      const wave=Math.sin(x*146-z*32)*.002+Math.cos(x*72+z*119)*.002;
      // Sweep by lifting and widening the crest, never by translating the
      // shell across the skull. Even the short side must cover its temple.
      const sweep=ease(-.048,.035,x);
      swept.setXYZ(i,x*(1+.12*crown)+.01*crown*ease(0,.061,x),
        y+crown*(.009+.028*front+.021*sweep+wave),z+crown*(.024*front-.008));
      const texture=Math.sin(x*221+y*74)*Math.sin(z*164-x*105)*.004+wave;
      coils.setXYZ(i,x+crown*(x*.34+texture),y+crown*(.046+texture),z+crown*((z-.05)*.19+texture));
    }else if(slot===0&&y>1.52&&z>.065){
      // Vary the bridge, cheek and lower face independently from jaw width.
      // All three envelopes taper to zero before the eyelid openings.
      const front=ease(.065,.14,z);
      const bridge=ease(1.581,1.604,y)*(1-ease(1.607,1.627,y))*ease(.144,.163,z);
      const cheek=ease(1.561,1.601,y)*(1-ease(1.602,1.628,y))*ease(.019,.046,Math.abs(x))*front;
      const chin=ease(1.52,1.545,y)*(1-ease(1.545,1.565,y))*front;
      swept.setXYZ(i,x*(1-.035*cheek),y-.003*chin,z+.004*bridge+.003*chin);
      coils.setXYZ(i,x*(1+.10*bridge+.08*cheek),y+.002*chin,z-.003*bridge+.005*cheek);
    }
    if(y>=1.519){
      // Carry skin, ears, eyes and hair together; taper the jaw before the
      // neck. A stronger chin, wider cheekbones and temples change the profile.
      const skull=ease(1.519,1.57,y);
      const jaw=skull*(1-ease(1.58,1.637,y));
      strong.setXYZ(i,x*(1+.047*skull+.087*jaw),y,z+.007*jaw*ease(.08,.14,z));
    }else if(slot!==8&&y>1.17&&y<1.485){
      const shoulder=Math.sin(Math.PI*(y-1.17)/.315)**2;
      strong.setXYZ(i,x*(1+.058*shoulder),y,z*(1+.076*shoulder));
    }else if(slot===2&&y>.92&&y<=1.17){
      const rib=ease(.93,1.07,y)*(1-ease(1.105,1.17,y));
      strong.setXYZ(i,x*(1+.044*rib),y,z*(1+.042*rib));
    }else if(slot===0&&y>.85&&y<=1.17){
      const arm=Math.sin(Math.PI*(y-.85)/.32)**2;
      strong.setXYZ(i,x+(x-Math.sign(x)*.216)*.15*arm,y,z*(1+.16*arm));
    }else if(((slot===0&&y<.745)||slot===4||slot===5)&&y>.13&&y<.93){
      const calf=Math.sin(Math.PI*(y-.13)/.8)**2;
      const volume=calf*(1-ease(.77,.91,y));
      strong.setXYZ(i,x+(x-Math.sign(x)*.101)*.102*volume,y,z*(1+.109*volume));
    }
  }
  geometry.morphAttributes.position=[swept,coils,strong];
}

// Appearance is local to the fictional shirt number. No member data is read.
// Independent weights give the same cut, face and build to either detail level.
const profiles=[
  [.08,.12,.19], [0,.83,.32], [0,0,.98], [.76,0,.07],
  [.38,.1,.79], [0,.46,.88], [.63,0,.36], [0,.09,.16],
  [0,.64,.04], [1,0,.9], [.33,.11,.08], [0,1,.62]
] as const;

export function fitFootballer(mesh:SkinnedMesh,id:number){
  const [swept,coils,strong]=profiles[id%profiles.length];
  const weights=mesh.morphTargetInfluences!;
  weights[0]=swept;weights[1]=coils;weights[2]=strong;
}
