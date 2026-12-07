/** A chat destination can finish loading after the router has finished moving focus. */
export function focusChatHeading(heading: HTMLElement, open: boolean) {
  if (open && (document.activeElement === document.body || document.activeElement?.matches('main'))) {
    heading.focus({preventScroll:true});
  }
}
