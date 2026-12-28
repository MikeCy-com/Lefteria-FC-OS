import type {BufferGeometry} from 'three';

/**
 * Tailor the two shared bind meshes before skeleton binding. Distances are
 * metres in the rest pose. Keep every seam, skin weight, UV and material range
 * so the closer and lighter silhouettes remain interchangeable in motion.
 */
export function shapeFootballer(geometry:BufferGeometry){
  const count=geometry.getAttribute('position').count;
  const seen=new Uint8Array(count),indices=geometry.getIndex()!;
  const position=geometry.getAttribute('position'),normal=geometry.getAttribute('normal');
  for(const {start,count:elements,materialIndex:slot} of geometry.groups){
    for(let element=start;element<start+elements;element++){
      const i=indices.getX(element);
      if(seen[i])continue;
      seen[i]=1;
      const x=position.getX(i),y=position.getY(i),z=position.getZ(i),side=Math.sign(x);
      if(slot===1&&y<.741){
        // Curl the four fingers along a knuckle arc towards the palm. Preserve
        // the opposable thumb and join the wrist without another animated bone.
        const radius=.066,depth=.741-y;
        const bend=depth/radius*Math.min(1,Math.max(0,(Math.abs(x)-.152)/.034));
        const sin=Math.sin(bend),cos=Math.cos(bend);
        const inward=side*radius*(1-cos);
        const lift=bend>0?depth*(1-sin/bend):0;
        position.setXYZ(i,x-inward,y+lift,(z+.019)*(1-Math.min(.31,depth*3.4))-.019);
        const nx=normal.getX(i),ny=normal.getY(i);
        normal.setXYZ(i,cos*nx+side*sin*ny,cos*ny-side*sin*nx,normal.getZ(i));
      }else if(y>1.17&&y<1.485&&slot!==6){
        // Ease the compression jersey out over the upper chest and deltoid.
        // Apply the same envelope on both sides of each sleeve seam.
        const shape=Math.sin(Math.PI*(y-1.17)/.315)**2;
        position.setXYZ(i,x*(1+.074*shape),y,z*(1+.095*shape));
      }else if(slot===8&&y<.15){
        // Seat the five raised lace rows on the instep. The authored rows
        // were occluded below the curved upper. Wrap each end to its eyelet.
        const row=Math.round((z+.006)/.017);
        const arch=.126-.009*row-.005*((Math.abs(x)-.101)/.026)**2;
        position.setY(i,arch+y-(.112-.006*row));
      }
    }
  }
}
