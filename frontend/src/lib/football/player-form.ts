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

/** Cloth and volume are fitted just once in bind space. Use the same
 * displacement at coincident panel edges, including split UV vertices. */
function fitPanels(geometry:BufferGeometry,slots:Uint8Array,colours:Uint8Array){
  const p=geometry.getAttribute('position');
  const indices=geometry.getAttribute('skinIndex'),weights=geometry.getAttribute('skinWeight');
  for(let i=0;i<p.count;i++){
    const slot=slots[i],x=p.getX(i),y=p.getY(i),z=p.getZ(i),ax=Math.abs(x),side=Math.sign(x);
    let shade=1;
    if(slot===2||slot===3){
      // A straight fall from the lower ribs to the waistband, with cloth
      // gathering on the flanks rather than clinging to the abdomen.
      const centre=1-ease(.152,.216,ax),upper=1-ease(1.34,1.457,y);
      const rib=bell(y-1.255,.122),waist=bell(y-1.103,.103),hem=1-ease(.926,1.04,y);
      const front=ease(.01,.12,z);
      const pull=ease(.035,.145,ax)*bell(y-1.07,.116)*ease(.92,.97,y);
      const diagonal=y+.34*ax-.1*x+.008*Math.sin(32*x);
      const folds=Math.sin(93*diagonal)+.45*Math.sin(141*(y-.23*x));
      const pleat=.0048*pull*folds;
      const seam=bell(y-.933,.012);
      const sleeve=ease(.153,.222,ax)*bell(y-1.31,.102);
      const width=x*(1+centre*(.077*waist+.044*rib-.036*hem)+.013*seam)
        +side*pleat+(x-side*.216)*.065*sleeve;
      const depth=z*(1+.045*sleeve+.015*seam)+centre*upper*
        (.012*waist*(1-front)-.016*bell(y-1.075,.23)-.012*front*rib+
         .006*front*bell(y-1.315,.058)-.021*bell(y-1.075,.072)*(1-front));
      p.setXYZ(i,width,y,depth+pleat*(z>0?1:-1));
      shade=1-.18*pull*(.9-.59*folds)-.13*seam-.11*front*bell(y-1.231,.04)*centre;
    }else if(slot===4&&y>.6){
      const belt=ease(.804,.936,y),leg=1-belt;
      const crease=leg*(.0038*Math.sin(74*x+16*y)+.0027*Math.sin(77*z+7*y));
      const flare=bell(y-.725,.062);
      p.setXYZ(i,x*(1-.087*belt)+side*crease*ease(.08,.15,ax)+.006*side*flare*ease(.09,.16,ax),
        y-.02*ease(.897,.975,y),z*(1-.19*belt)+crease-.011*belt-.012*bell(y-.812,.062)*ease(.025,.134,z));
      shade=1-.25*belt-.13*leg*(1+Math.sin(74*x+16*y));
    }else if(slot===0&&y>.848&&y<1.244&&ax>.135){
      // Biceps, extensor ridge, elbow and taper into the wrist.
      const muscle=bell(y-1.188,.06),forearm=bell(y-1.018,.056);
      const elbow=bell(y-1.095,.032),rim=ease(.85,.913,y)*(1-ease(1.215,1.244,y));
      const volume=rim*(.175*muscle+.075*forearm-.042*elbow);
      p.setXYZ(i,x+(x-side*.213)*volume,y,z*(1+volume)+rim*(.005*muscle-.006*elbow));
      shade=1-.19*elbow*ease(.012,.049,z)-.1*forearm*(1-ease(.18,.22,ax));
    }else if(slot===0&&y>.435&&y<.71){
      // A patella in front of the joint, medial and lateral quadriceps at
      // different heights, and a shallow crease behind the flexed knee.
      const outside=ease(.071,.138,ax);
      const quad=(1-outside)*bell(y-.561,.049)+outside*bell(y-.641,.072);
      const knee=bell(y-.493,.035),front=ease(.008,.053,z),rim=ease(.435,.463,y)*(1-ease(.66,.707,y));
      p.setXYZ(i,x+(x-side*.101)*rim*(.117*quad-.03*knee),y,
        z+rim*((.009*knee+.007*quad)*front+(.006*knee-.009*quad)*(1-front)));
      shade=1-.24*bell(y-.469,.019)*front-.2*knee*(1-front)-.12*quad*(1-outside);
    }else if(slot===5){
      const belly=bell(y-.337,.063),inside=1-ease(.078,.132,ax);
      const rim=ease(.138,.214,y)*(1-ease(.39,.431,y));
      const ridge=.003*bell(ax-.112,.028)*ease(.004,.036,z);
      p.setXYZ(i,x-side*.003*belly*inside,y,z+rim*(ridge-.008*belly*inside));
      shade=1-.13*inside*belly-.22*bell(y-.184,.014);
    }
    if(shade!==1)colours.fill(Math.round(colours[3*i]*Math.max(.5,Math.min(1,shade))),3*i,3*i+3);

    // Keep the entire waistband inside the jersey when a high knee lifts.
    // Fade thigh weights smoothly into the trunk across the seat. Both
    // garments meet on the same transform, even during a twisting kick.
    if((slot===4||slot===2)&&y>.718&&y<1.12){
      const lock=ease(.718,.873,y);
      let transferred=0,trunk=-1,empty=-1;
      for(let j=4*i;j<4*i+4;j++){
        const w=weights.array[j];
        if(indices.array[j]===0&&(trunk<0||w>0))trunk=j;
        else if(!w)empty=j;
        else if(indices.array[j]===8||indices.array[j]===11){
          transferred+=w*lock;weights.array[j]=w*(1-lock);
        }
      }
      if(transferred){
        const index=trunk>=0?trunk:empty;
        if(index<0)throw Error('Missing waist influence');
        indices.array[index]=0;weights.array[index]+=transferred;
      }
    }
  }
}

/** Tailor the two shared bind meshes before skeleton binding. Distances are
 * metres in the rest pose. Both detail levels use the same anatomical regions. */
export function shapeFootballer(geometry:BufferGeometry,fittedFootwear=false){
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
    }else if(slot===7&&!fittedFootwear){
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
  fitPanels(geometry,slots,colours);
  const sourceNormals=normal.array.slice();
  geometry.computeVertexNormals();
  for(let i=0;i<position.count;i++){
    const x=sourceNormals[i*3],y=sourceNormals[i*3+1],z=sourceNormals[i*3+2];
    const skin=slots[i]===0&&position.getY(i)<1.25;
    if(skin&&normal.getX(i)*x+normal.getY(i)*y+normal.getZ(i)*z>.76){
      const a=.38*x+.62*normal.getX(i),b=.38*y+.62*normal.getY(i),c=.38*z+.62*normal.getZ(i);
      const length=Math.hypot(a,b,c);
      normal.setXYZ(i,a/length,b/length,c/length);
    }else if(slots[i]<2||slots[i]>=6||slots[i]===4&&position.getY(i)<.15||
       normal.getX(i)*x+normal.getY(i)*y+normal.getZ(i)*z<.65){
      normal.setXYZ(i,x,y,z);
    }
  }
  geometry.setAttribute('color',new BufferAttribute(colours,3,true));
  playerProfiles(geometry,slots);
}
