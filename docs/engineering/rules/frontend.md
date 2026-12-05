# Frontend

Applies to `frontend/src/**`, `frontend/tests/**`.

- Build real screens on SvelteKit and TypeScript. Call ASP.NET Core through the generated client in `frontend/src/lib/api/`. Do not hand-edit the generated schema.
- Every changed view needs a loading state, an empty state, and a visible failure. Do not leave a spinner running after the request fails.
- Do not substitute mock data or a static placeholder for a workflow the API already owns.
- Public UI lives in `frontend/src/lib/public/`, admin UI in `frontend/src/lib/admin/`, and the five mobile roles in `frontend/src/lib/mobile/`. `/cart`, `/register`, and `/profile` stay redirects.
- A route guard is not authorization. The API still has to allow the action.
- Preserve a working control when you change its layout. Run `npm test` and `npm run check` in `frontend/` for the slice you edit.
