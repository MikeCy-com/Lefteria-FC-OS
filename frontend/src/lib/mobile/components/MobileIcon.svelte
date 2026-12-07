<script lang="ts">
  import type { MobileIconName } from './component-types.ts';

  let { name, size = 24 }: { name: MobileIconName; size?: number } = $props();
  const paths: Record<MobileIconName, readonly string[]> = {
    search: ['M18 10a8 8 0 1 1-16 0 8 8 0 0 1 16 0Z','m16 16 5 5'],
    refresh: ['M20 7a8 8 0 0 0-14-2L3 8m0-5v5h5','M4 17a8 8 0 0 0 14 2l3-3m0 5v-5h-5'],
    target: ['M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0Z','M18 12a6 6 0 1 1-12 0 6 6 0 0 1 12 0Z','M14 12a2 2 0 1 1-4 0 2 2 0 0 1 4 0Z'],
    star: ['m12 2 3.1 6.3 6.9 1-5 4.9 1.2 6.8-6.2-3.2L5.8 21 7 14.2l-5-4.9 6.9-1L12 2Z'],
    clock: ['M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0Z','M12 6v6l4 2'],
    settings: ['M3 7h11m4 0h3M3 17h3m4 0h11','M18 7a2 2 0 1 1-4 0 2 2 0 0 1 4 0Zm-8 10a2 2 0 1 1-4 0 2 2 0 0 1 4 0Z'],
    home: ['m3 10 9-7 9 7v9a2 2 0 0 1-2 2h-4v-7H9v7H5a2 2 0 0 1-2-2z'],
    book: ['M12 5v16m0-16C9 3 5 3 2 4v15c4-1 7-1 10 2 3-3 6-3 10-2V4c-3-1-7-1-10 1Z'],
    bag: ['m5 3-3 4v12a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2V7l-3-4Z','M2 7h20m-6 4a4 4 0 0 1-8 0'],
    gamepad: ['M6 7h12c2 0 3 2 3.4 4.4l.6 4.2c.5 3-1.9 4.2-3.6 2.6L15 15H9l-3.4 3.2C3.8 20 1.4 18.5 2 15.6l.6-4.2C3 9 4 7 6 7Z','M5.5 11h5m-2.5-2.5v5M16 11h.01m2.5 2h.01'],
    close: ['m6 6 12 12M18 6 6 18'],
    film: ['M3 3h18v18H3zM7 3v18M17 3v18M3 8h4m-4 8h4m10-8h4m-4 8h4M7 12h10'],
    news: ['M4 4h15v16H5a2 2 0 0 1-2-2V6m16 2h3v10a2 2 0 0 1-2 2M7 8h8M7 12h8M7 16h5'],
    crest: ['m12 2 8 3v7c0 5-5 8-8 10-3-2-8-5-8-10V5Z'],
    chart: ['M3 3v18h18M7 16v-4m5 4V7m5 9v-6'],
    calendar: ['M5 5h14a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2Z', 'M7 3v4m10-4v4M3 11h18M7 15h1m3 0h1m3 0h1m-9 3h1m3 0h1'],
    users: ['M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2', 'M17 4a4 4 0 0 1 0 8m5 9v-2a4 4 0 0 0-3-3.9', 'M13 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0Z'],
    messages: ['M21 11.5a8.5 8.5 0 0 1-.9 3.8 8.5 8.5 0 0 1-7.6 4.7 8.5 8.5 0 0 1-3.8-.9L3 21l1.9-5.7a8.5 8.5 0 0 1-.9-3.8 8.5 8.5 0 0 1 4.7-7.6 8.5 8.5 0 0 1 3.8-.9h.5a8.5 8.5 0 0 1 8 8v.5Z'],
    menu: ['M4 6h16M4 12h16M4 18h16'],
    bell: ['M18 8a6 6 0 0 0-12 0c0 7-3 7-3 9h18c0-2-3-2-3-9', 'M10 21h4'],
    user: ['M20 21v-2a7 7 0 0 0-14 0v2', 'M17 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0Z'],
    plus: ['M12 5v14M5 12h14'],
    chevron: ['m6 9 6 6 6-6'],
    arrow: ['M4 12h16m-6-6 6 6-6 6'],
    phone: ['M7 3 4 4c-2 1 0 7 4 11s10 6 11 4l2-3-5-3-2 2c-3-1-5-3-6-6l2-2-3-4Z'],
    shield: ['m12 3 8 3v6c0 5-8 9-8 9s-8-4-8-9V6l8-3Z', 'm8 12 3 3 5-6'],
    trophy: ['M8 3h8v6a4 4 0 0 1-8 0V3Z', 'M8 5H4v3a4 4 0 0 0 4 4m8-7h4v3a4 4 0 0 1-4 4M12 13v7m-4 1h8'],
    cart: ['M3 3h2l2.5 12h11L21 7H6', 'M10 20a1 1 0 1 1-2 0 1 1 0 0 1 2 0Zm9 0a1 1 0 1 1-2 0 1 1 0 0 1 2 0Z'],
    wallet: ['M20 7H5a2 2 0 0 1 0-4h13v4m2 0a1 1 0 0 1 1 1v12H5a2 2 0 0 1-2-2V5', 'M21 11h-6v5h6m-3-2.5h.01'],
    grid: ['M3 3h7v7H3V3Zm11 0h7v7h-7V3ZM3 14h7v7H3v-7Zm11 0h7v7h-7v-7Z'],
    back: ['M20 12H4m6-6-6 6 6 6'],
    check: ['m5 12 4 4L19 6']
  };
</script>

<svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor"
  stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
  {#each paths[name] as d}<path {d} />{/each}
</svg>
