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

First increment: owner-only SQL functions, RLS overlay, extended registry
owner allowlist and disposable rollback test. No new runtime grants, public
projection wiring, HTTP routes or interface yet. Next use the existing
Greek shared picker, 1200 × 1200 guidance and a dedicated public merchandise
image editor. Do not edit the private POS catalog or enable checkout,
payments, public product creation or stock writes. No production deployment.
