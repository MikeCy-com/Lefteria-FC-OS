import test from 'node:test';
import assert from 'node:assert/strict';
import {MeshStandardMaterial,Ray,Texture,Vector3} from 'three';
import {createFootballAthletes} from '../src/lib/mobile/football-iq-athlete.ts';
import {createFootballPlayerGeometry} from '../src/lib/football/players.ts';

const requests=[];
const resources={geometry:g=>g,material:m=>m,texture:t=>t,brand(){},
  standard:(color,params)=>new MeshStandardMaterial({color,...params}),
  canvasMap:()=>({map:new Texture()}),imageMap:path=>{requests.push(path);return new Texture();}};
const make=createFootballAthletes(resources);
const players=Array.from({length:22},(_,id)=>make({id,attacker:id<11}));

function indices(g,slot){
  const {start,count}=g.groups[slot];
  return g.index.array.subarray(start,start+count);
}

test('every practice player shares one pair, one boot map and the existing skinned draws',()=>{
  assert.equal(requests.filter(path=>path.endsWith('playerx-boots.jpg')).length,1);
  const surface=players[0].mesh.material[7];
  for(const a of players){
    for(const level of ['mesh','distantMesh']){
      const mesh=a[level];
      assert.equal(mesh.material[7],surface);
      assert.equal(mesh.geometry,players[0][level].geometry);
      assert.equal(mesh.geometry.groups.length,10);
      assert.equal(mesh.skeleton,a.mesh.skeleton);
    }
  }
});

for(const [detail,level,perFoot] of [['near','mesh',1100],['distant','distantMesh',300]]){
  const g=players[0][level].geometry;
  const {position,normal,uv,skinIndex,skinWeight}=g.attributes;
  const boots=indices(g,7);
  const point=i=>new Vector3().fromBufferAttribute(position,i);

  test(detail+' boots replace the previous soles and laces within both geometry budgets',()=>{
    const stock=createFootballPlayerGeometry(resources,detail);
    assert.ok(position.count<stock.attributes.position.count);
    assert.ok(g.index.count<stock.index.count);
    assert.equal(boots.length,6*perFoot);
    for(const slot of [4,8]){
      assert.ok(indices(stock,slot).some(i=>stock.attributes.position.getY(i)<.15));
      assert.ok(indices(g,slot).every(i=>position.getY(i)>.15));
    }
    assert.equal(Math.min(...Array.from(boots,i=>position.getY(i))),0);
    for(let i=0;i<boots.length;i+=6){
      // A reflection must reverse triangle winding without flipping texture space.
      for(const [a,b] of [[0,3],[1,5],[2,4]]){
        const l=boots[i+a],r=boots[i+b];
        assert.ok(position.getX(l)<0&&position.getX(l)===-position.getX(r));
        assert.equal(position.getY(l),position.getY(r));
        assert.equal(position.getZ(l),position.getZ(r));
        assert.ok(normal.getX(l)===-normal.getX(r));
        assert.equal(uv.getX(l),uv.getX(r));assert.equal(uv.getY(l),uv.getY(r));
        assert.equal(skinIndex.getX(l),10);assert.equal(skinIndex.getX(r),13);
        assert.equal(skinWeight.getX(l),1);assert.equal(skinWeight.getX(r),1);
      }
    }
  });

  test(detail+' sock edges are enclosed by both uppers and travel with the ankles through flexion',()=>{
    const model=players[2],mesh=model[level],hit=new Vector3();
    const triangles=Array.from(boots,point);
    for(const [side,leg] of [[-1,model.leftLeg],[1,model.rightLeg]]){
      const edge=[...new Set(indices(g,5))].filter(i=>position.getY(i)<.076&&position.getX(i)*side>0);
      assert.ok(edge.length>=6);
      for(const i of edge){
        const v=point(i),axis=new Vector3(.098*side,v.y,-.021);
        const ray=new Ray(v,v.clone().sub(axis).normalize());
        let enclosed=false;
        for(let j=0;j<triangles.length;j+=3){
          if(ray.intersectTriangle(triangles[j],triangles[j+1],triangles[j+2],false,hit)
            &&hit.distanceTo(v)<.05){
            assert.ok(hit.distanceTo(v)>.001);enclosed=true;
          }
        }
        assert.ok(enclosed,'the bottom sock ring must sit inside its own boot');
      }
      const samples=[...edge,...new Set(boots.filter(i=>position.getX(i)*side>0))];
      function local(){
        model.group.updateMatrixWorld(true);
        const inv=leg.end.matrixWorld.clone().invert();
        return samples.map(i=>mesh.getVertexPosition(i,new Vector3()).applyMatrix4(mesh.matrixWorld).applyMatrix4(inv));
      }
      const rest=local();
      for(const angle of [-.54,.34,0]){
        leg.joint.rotation.x=-Math.abs(angle);
        leg.end.rotation.set(angle,angle*.39,angle*.27);
        assert.ok(local().every((v,i)=>v.distanceTo(rest[i])<.000001));
      }
    }
  });
}
