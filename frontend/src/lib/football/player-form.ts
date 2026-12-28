import {BufferAttribute,type BufferGeometry} from 'three';
import {ease,playerProfiles} from './player-profiles.ts';

const bell=(value:number,radius:number)=>Math.exp(-((value/radius)**2));

// Small-scale occlusion stays with the skinned surface as it moves. Work in
// linear colour and rely on the original local skin and hair maps for detail.
function shade(slot:number,x:number,y:number,z:number){
  const side=Math.abs(x);
  if(slot===0){
    if(y>1.47){
      const face=ease(.085,.136,z);
      const eye=bell(side-.03,.021);
      const brow=eye*bell(y-1.658+.15*Math.abs(side-.031),.0055);
      const socket=eye*bell(y-1.642,.016);
      const chin=bell(y-1.541,.027)*ease(.056,.118,z);
      const mouth=bell(y-1.565,.004)*bell(x,.025);
      const neck=bell(y-1.518,.045);
      // An undercut beneath the alpha-mapped strands covers the scalp at
      // oblique viewing angles, including when a distant UV island narrows.
      const hairline=1.592+.107*ease(-.015,.145,z)+.02*ease(.056,.076,side);
      const scalp=ease(hairline,hairline+.025,y);
      return (1-.27*neck-.21*chin-face*(.66*brow+.3*socket+.3*mouth))*(1-.965*scalp);
    }
    return 1-.31*bell(y-1.219,.041)-.33*bell(y-.681,.043)-.16*bell(y-.437,.025);
  }
  if(slot===1)return .97-.22*bell(y-.739,.03);
  if(slot===2||slot===3){
    const pit=bell(side-.17,.04)*bell(y-1.273,.088);
    const seam=bell(y-1.225,.012)*ease(.15,.2,side);
    return 1-.41*pit-.16*seam-.25*bell(y-1.481,.049)-.14*bell(y-.934,.021);
  }
  if(slot===4)return y<.15?.7:1-.26*bell(y-.926,.031)-.3*bell(x,.039);
  if(slot===5)return 1-.28*bell(y-.124,.038)-.17*bell(y-.428,.012);
  if(slot===6)return .57+.4*ease(1.6,1.746,y);
  return 1;
}

/** Tailor the two shared bind meshes before skeleton binding. Distances are
 * metres in the rest pose. Both detail levels use the same anatomical regions. */
export function shapeFootballer(geometry:BufferGeometry){
  const position=geometry.getAttribute('position'),normal=geometry.getAttribute('normal');
  const uv=geometry.getAttribute('uv'),indices=geometry.getIndex()!;
  const slots=new Uint8Array(position.count),colours=new Uint8Array(position.count*3);
  for(const {start,count,materialIndex} of geometry.groups){
    for(let n=start;n<start+count;n++)slots[indices.getX(n)]=materialIndex!;
  }
  for(let i=0;i<position.count;i++){
    const slot=slots[i],x=position.getX(i),y=position.getY(i),z=position.getZ(i),side=Math.sign(x);
    const tone=Math.round(255*Math.max(.025,shade(slot,x,y,z)));
    colours.fill(tone,i*3,i*3+3);
    if(slot===1&&y<.792){
      // Curl each finger around a shared knuckle axis. Every point on the
      // same phalanx follows the same arc, retaining the finger thickness
      // instead of stretching its two sides through different angles.
      const thumb=ease(.018,.024,z)*(1-ease(.174,.192,Math.abs(x)));
      const radius=.041,depth=Math.max(0,.733-y)*(1-thumb);
      const bend=depth/radius,sin=Math.sin(bend),cos=Math.cos(bend);
      const spread=ease(0,.105,depth);
      const offset=Math.abs(x)-.216+.017*spread;
      const tuck=thumb*(1-ease(.703,.792,y));
      position.setXYZ(i,side*(.216-radius*(1-cos)+offset*cos+.018*tuck),
        y+depth-radius*sin-offset*sin+.006*tuck,(z+.019)*(1-.25*spread)-.019-.015*tuck);
      const nx=normal.getX(i),ny=normal.getY(i);
      normal.setXYZ(i,cos*nx+side*sin*ny,cos*ny-side*sin*nx,normal.getZ(i));
    }else if(y>1.17&&y<1.485){
      // Round the sleeve into the deltoid and take the excess width off
      // the shoulder cap. Keep the outside of the arm clear of the ribcage.
      const chest=Math.sin(Math.PI*(y-1.17)/.315)**2;
      const arm=ease(.159,.211,Math.abs(x));
      const bicep=arm*bell(y-1.227,.075);
      const shoulder=chest*ease(.209,.285,Math.abs(x));
      const width=x*(1+.031*chest)+(x-side*.216)*.076*bicep-side*.01*shoulder;
      position.setXYZ(i,width,y,z*(1+.039*chest+.15*bicep));
    }else if(slot===0&&y>.84&&y<=1.17){
      const forearm=ease(.845,1.016,y)*(1-.74*ease(1.06,1.17,y));
      position.setXYZ(i,x+(x-side*.216)*.13*forearm,y,z*(1+.107*forearm));
    }else if(slot===0&&y>.52&&y<.723){
      // Use the existing knee opening. The thigh swells above the kneecap,
      // then eases back into the shorts before the shared cut line.
      const quad=Math.sin(Math.PI*(y-.52)/.203)**2;
      position.setXYZ(i,x+(x-side*.101)*.088*quad,y,z*(1+.098*quad));
    }else if(slot===2){
      // Loosen the gathered fabric above the waistband. The positional
      // envelope reaches zero on both seams, including duplicated UV vertices.
      const belt=bell(y-1.03,.099)*ease(.92,.948,y)*(1-ease(1.12,1.17,y));
      const fold=Math.sin(81*y+18*x+1.6*Math.sin(x*22))+.48*Math.sin(138*y-21*x);
      const loosen=1+belt*(.013+.021*fold);
      position.setXYZ(i,x*loosen,y,z*loosen);
    }else if(slot===4&&y>.6){
      const cloth=1-ease(.691,.917,y);
      const crease=Math.sin(80*z+14*y)+.55*Math.cos(76*x-24*y);
      const taper=cloth*(.054-.029*crease);
      const outside=ease(.132,.185,Math.abs(x));
      position.setXYZ(i,x-(x-side*.101)*taper*ease(0,.036,Math.abs(x)),y+.017*outside*cloth,z*(1-taper));
    }else if(slot===4){
      // Sole and studs occupy the same draw as the shorts. Keep the boot
      // undersides in the solid black portion of the shorts texture.
      uv.setXY(i,.25,.52);
    }else if(slot===5){
      const calf=bell(y-.343,.074),achilles=bell(y-.205,.052);
      const cuff=bell(y-.421,.015);
      position.setXYZ(i,x+(x-side*.101)*(.098*calf+.022*cuff-.078*achilles),
        y,z*(1+.09*calf+.026*cuff-.062*achilles));
    }else if(slot===7){
      // Narrow the toe box and tuck the heel into the ankle. Preserve the
      // strike point, stud height and toe clearance used by the ball solver.
      const taper=.105*ease(.036,.16,z)+.07*(1-ease(-.075,-.015,z));
      position.setX(i,x-(x-side*.101)*taper);
      position.setY(i,y-.006*ease(.095,.182,z)*ease(.012,.058,y));
    }else if(slot===8&&y<.15){
      const row=Math.round((z+.006)/.017);
      const arch=.126-.009*row-.005*((Math.abs(x)-.101)/.026)**2;
      position.setY(i,arch+y-(.112-.006*row));
    }
  }
  // Recover light and shade on the tailored panels. At open cuts and split
  // UVs, retain the authored normal if the local triangle fan is incomplete.
  const sourceNormals=normal.array.slice();
  geometry.computeVertexNormals();
  for(let i=0;i<position.count;i++){
    const x=sourceNormals[i*3],y=sourceNormals[i*3+1],z=sourceNormals[i*3+2];
    if(slots[i]<2||slots[i]>=6||slots[i]===4&&position.getY(i)<.15||
       normal.getX(i)*x+normal.getY(i)*y+normal.getZ(i)*z<.65){
      normal.setXYZ(i,x,y,z);
    }
  }
  geometry.setAttribute('color',new BufferAttribute(colours,3,true));
  playerProfiles(geometry,slots);
}
