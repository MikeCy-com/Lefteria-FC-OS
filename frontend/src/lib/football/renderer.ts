/** Shared presentation settings; rendering resolution never affects training state. */
import * as THREE from 'three';
import type {FootballGraphicsQuality} from './graphics-quality.ts';

export const FOOTBALL_PIXEL_BUDGET=1_600_000;
export const FOOTBALL_HIGH_PIXEL_BUDGET=4_500_000;
export const FOOTBALL_ECONOMY_PIXEL_BUDGET=700_000;

/** Explicit high-quality rendering is opt-in. The capped framebuffer protects weak phones and large monitors. */
export function footballPixelRatio(width:number,height:number,deviceRatio:number,quality:FootballGraphicsQuality='auto'){
  const ratio=Number.isFinite(deviceRatio)&&deviceRatio>0?deviceRatio:1;
  const area=Number.isFinite(width)&&Number.isFinite(height)&&width>0&&height>0?width*height:1;
  const cap=quality==='high'?3:quality==='economy'?1.25:2;
  const budget=quality==='high'?FOOTBALL_HIGH_PIXEL_BUDGET:
    quality==='economy'?FOOTBALL_ECONOMY_PIXEL_BUDGET:FOOTBALL_PIXEL_BUDGET;
  return Math.min(ratio,cap,Math.sqrt(budget/area));
}

export function configureFootballRenderer(renderer:THREE.WebGLRenderer){
  renderer.outputColorSpace=THREE.SRGBColorSpace;
  renderer.toneMapping=THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure=1.02;
  renderer.shadowMap.enabled=true;
  renderer.shadowMap.type=THREE.PCFShadowMap;
  renderer.setClearColor('#b8d2df');
}
