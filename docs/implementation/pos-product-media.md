# Private POS product images

The private POS catalog and imported public shop are separate data domains.
Use the existing media registry with owner kind `pos_product`, exact
organization and persisted product ID. Staging requires the same manager/
super-admin role and current grant as the existing catalog writer. A
cashier receives no new access to catalog management or private images.

A staged image never changes the saved product or any price, stock,
variant or sale. The exact product/variant reference trigger prevents
cross-product attachment. Images remain private even when attached to a
saved product. Public media readers and the imported public shop catalog
do not expose these images.

This first increment adds the scoped SQL staging and read wrappers and
rollback-only synthetic verification. Runtime EXECUTE grants, the existing
versioned product writer's canonical managed-URL validation, the upload API,
the shared 1200 × 1200 product picker and HTTP/browser tests remain next.
Do not merge the stacked branch before its dependency and integrated
verification pass. No automatic public product publication, changes to
checkout/payment/stock or production deployment.
