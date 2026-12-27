# Public merchandise image management

Public merchandise is the existing imported public-sections product
projection, not the private POS catalog. A distinct `shop_product` owner
kind and exact organization/source product ID prevent private POS reuse.
The image-only overlay preserves the imported identity, price, description,
stock, sizes and delivery options. A manager with current shop authority
stages an image privately and explicitly saves its reference using the
expected image revision. Restoring the original clears only the override.

Public image delivery requires a ready current signed product snapshot, the
exact saved override and its corresponding published asset and variant.
Unapproved replacements remain private. Withdrawn or missing source items
cannot serve images. No public image activation follows upload alone.

The admin editor is linked under POS & Κατάστημα at `/admin/shop-images`.
It reuses the existing Greek picker (1200 × 1200 px guidance), scope-bound
selection, local/private preview, cancellation and retry. Explicit website
save uses the current expected revision; restore removes the override and
returns to the imported image. The editor cannot change product details.

Exact cookie-authenticated routes:
- GET /api/admin/website/shop-products?organization_id=...
- POST /api/admin/website/shop-products/{id}/media?organization_id=...
- PUT /api/admin/website/shop-products/{id}/image?organization_id=...
  JSON: expected_version (integer), asset_id (canonical UUID or null),
  variant (original/large/medium/small or null). Null pair restores source.
The API returns only the scoped image catalog or verified saved revision.
Only the restricted admin runtime receives these owner-specific functions;
public runtime receives the exact approved image projection and raster
reader, not raw tables or any private POS media.

Disposable SQL, authenticated HTTP and frontend regression tests are included.
Fresh CI and browser interaction verification are required. No public
product creation, payment, checkout, stock writes or deployment.
