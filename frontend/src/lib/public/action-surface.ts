/** Position a small action surface within the visual viewport, including zoom. */
export function actionSurfacePosition(
  anchor: {left:number;right:number;top:number;bottom:number},
  surface: {width:number;height:number},
  viewport: {left:number;top:number;width:number;height:number},
  alignment: 'center'|'end' = 'end'
) {
  const edge=8, gap=8;
  const minLeft=viewport.left+edge, minTop=viewport.top+edge;
  const maxRight=viewport.left+viewport.width-edge;
  const maxBottom=viewport.top+viewport.height-edge;
  const maxWidth=Math.max(0,viewport.width-edge*2),width=Math.min(surface.width,maxWidth);
  const desiredLeft=alignment==='center'?(anchor.left+anchor.right-width)/2:anchor.right-width;
  const left=Math.max(minLeft,Math.min(desiredLeft,maxRight-width));
  const below=maxBottom-anchor.bottom-gap, above=anchor.top-gap-minTop;
  const useAbove=surface.height>below && above>below;
  // A tooltip can overlap the anchor when necessary to keep its complete label readable.
  const availableHeight=Math.max(0,alignment==='center'?viewport.height-edge*2:useAbove?above:below);
  const height=Math.min(surface.height,availableHeight);
  const top=Math.max(minTop,Math.min(useAbove?anchor.top-gap-height:anchor.bottom+gap,maxBottom-height));
  return {left,top,maxWidth,maxHeight:availableHeight};
}

/** Bound dimensions before measuring: CSS 100vw alone does not cover pinch zoom. */
export function placeActionSurface(anchor:HTMLElement,surface:HTMLElement,alignment:'center'|'end'='end') {
  const viewport=visualViewportBounds(window);
  surface.style.setProperty('--action-available-width',`${Math.max(0,viewport.width-16)}px`);
  surface.style.maxHeight=`${Math.max(0,viewport.height-16)}px`;
  const position=actionSurfacePosition(anchor.getBoundingClientRect(),surface.getBoundingClientRect(),viewport,alignment);
  surface.style.left=`${position.left}px`;surface.style.top=`${position.top}px`;
  surface.style.maxHeight=`${position.maxHeight}px`;
}

export function visualViewportBounds(win:Window) {
  const view=win.visualViewport;
  return {left:view?.offsetLeft??0,top:view?.offsetTop??0,
    width:view?.width??win.innerWidth,height:view?.height??win.innerHeight};
}

/** Detect actual movement after placement, not a queued event from earlier focus scrolling. */
export function actionSurfaceGeometry(anchor:HTMLElement) {
  const rect=anchor.getBoundingClientRect(),viewport=window.visualViewport;
  return [rect.left,rect.top,rect.width,rect.height,window.scrollX,window.scrollY,
    window.innerWidth,window.innerHeight,viewport?.offsetLeft,viewport?.offsetTop,
    viewport?.width,viewport?.height,viewport?.scale].join(':');
}
