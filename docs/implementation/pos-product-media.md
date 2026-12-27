# Private POS product images

The private POS catalog and imported public shop are separate data domains.
Use the existing media registry with owner kind `pos_product`, exact
organization and persisted product ID. Staging requires the same manager/
super-admin role and current grant as the existing catalog writer. A
cashier receives no new access to catalog management or private images.

The exact WebAdmin multipart route `POST /api/admin/pos/products/{id}/media?organization_id=...`
reuses the current cookie and credential checks, shop:write capability,
bounded image sanitizer, origin guard and idempotency key. Preauthorization
uses the existing reviewed catalog reader, not direct POS table access.
Only the restricted admin runtime receives the media staging and read grants.
The private image reader is omitted from delivery when the startup Academy
MVP-only release boundary disables POS; public media readers are unchanged.

A staged image never changes the saved product or any price, stock,
variant or sale. The exact product/variant reference trigger prevents
cross-product attachment. The existing audited full-product writer accepts
canonical managed references only for existing products, retains its version
check and entire variant validation, and commits the same audit event.
Images remain private even when attached to a saved product. The imported
public shop catalog is not exposed or modified.

The existing Greek product editor uses the shared 1200 × 1200 image picker,
local preview, cancellation, retry, replacement and removal. Scope includes
current authority, owner, product ID, revision and selected image. Save a
new product first, then upload and save its image through the existing editor.

Disposable SQL, authenticated HTTP and frontend regression checks cover
ownership, exact bytes, staged privacy, replay, replacement, unchanged
prices, cashier/revocation denial and MVP routing. Fresh CI is required.
The separate public shop image editor remains outstanding. No changes to
checkout/payment/stock, automatic publication or production deployment.
