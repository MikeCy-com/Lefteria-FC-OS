# Public app info read

Anonymous `GET /api/app/info` reports whether one published Android package record exists. With no `published` row it returns HTTP 200, `Cache-Control: no-store`, `android_available` false, null `version`, `version_code` and `updated_at`, and `size_bytes` 0. One `published` row returns `android_available` true and that row's version, version code, size and update time. `ios_available` stays false and `ios_app_store_url` stays null. A `withheld` row stays hidden. The response never includes `next_version`, `next_version_code`, `can_autorebuild` or `uploaded_by`.

The original Lefteria FC handler at `380b4022f0ab0db95fbc52a8613711160a5037a5` reads a local APK and also returns the next rebuild version and whether the Bubblewrap script exists. This read keeps the absent-file availability document and drops the rebuild preview. The table stores no APK bytes.

`GET /api/app/android` and `GET` of the admin upload, rebuild and rebuild-status paths stay unregistered. An untrusted `POST` or `DELETE` on those admin paths is stopped by the existing admin origin guard before any handler. There is no `/download` page in this slice. The runtime role may execute `public_content.read_public_app_info()` only. Rollback drops the function and table when the table is empty. If any row exists, rollback raises `public_app_package_down_refuses_populated_table` and recovery is forward.

The migration inserts nothing. The identity check revokes and restores EXECUTE on `public_content.read_public_app_info()` before the read, because an earlier migration replay recreates the function without that grant. No staging or production deploy is part of this slice.
