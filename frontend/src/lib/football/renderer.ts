/** Shared presentation settings; rendering resolution never affects training state. */
import * as THREE from 'three';

export const FOOTBALL_PIXEL_BUDGET=1_600_000;

/** Preserve sharp phone silhouettes without an unbounded high-DPI framebuffer. */
export function footballPixelRatio(width:number,height:number,deviceRatio:number){
  const ratio=Number.isFinite(deviceRatio)&&deviceRatio>0?deviceRatio:1;
  const area=Number.isFinite(width)&&Number.isFinite(height)&&width>0&&height>0?width*height:1;
  return Math.min(ratio,2,Math.sqrt(FOOTBALL_PIXEL_BUDGET/area));
}

export function configureFootballRenderer(renderer:THREE.WebGLRenderer){
  renderer.outputColorSpace=THREE.SRGBColorSpace;
  renderer.toneMapping=THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure=1.02;
  renderer.shadowMap.enabled=true;
  renderer.shadowMap.type=THREE.PCFShadowMap;
  renderer.setClearColor('#b8d2df');
}
