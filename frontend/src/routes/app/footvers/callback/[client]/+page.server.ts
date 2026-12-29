import { error } from '@sveltejs/kit';
import type { PageServerLoad } from './$types';

// Keep this route so old links cannot fall through to the OS catch-all.
export const load: PageServerLoad = () => {
  error(410, 'Η σύνδεση ολοκληρώνεται μόνο από την εφαρμογή FootVers στο κινητό.');
};
