# Quality assurance

Applies to `frontend/tests/**`, `backend/tests/**`, `deploy/**/*.test.*`, `docs/implementation/browser-verification.md`, `.github/workflows/browser-ui-visual-audit.yml`, `.github/workflows/rewrite-build.yml`.

- Run the existing test that covers the change. Frontend behavior uses `npm test` in `frontend/`. Permission changes also run `dotnet run --project backend/tests/LefteriaFc.PolicyChecks --configuration Release`.
- For a visible change, open the running app on a desktop width and a phone width. Use the role the change affects. Record console errors and failed API requests.
- A green CI workflow is not enough. The acceptance path has to be exercised on the app or by a test you ran.
- A fixed bug gets a regression test that fails before the fix and passes after it.
- Keep screenshots with the result when the change is visual. Do not accept a screenshot of a loading spinner as proof the workflow works.
- Reject a slice that still uses mock data, an endless loading state, or an untested private action.
