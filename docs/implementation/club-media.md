# Club crest and stadium media

The existing club-profile editor authorizes settings:write and saves a
versioned public profile edit. Retain that policy. The registry uses the
`club` owner kind and a slot-prefixed hash of the immutable imported
club ID. Crest and stadium images are distinct owners even within the
same organization. A staged upload never updates the public club profile.

The public reader requires a ready import, the exact saved edit and
the matching slot and variant. Replacing one field leaves the other
unchanged. Removing an edit revokes public access to its managed images.
The staging and private-reader functions remain inaccessible to runtime
roles in this first increment.

Next wire the existing settings authority, restricted database grants,
shared sanitizer, API contracts and scoped editor controls. Recommend
1200 × 1200 transparent PNG for the crest and 1920 × 1080 for the stadium
image. Preserve the currently approved crest and brand; never replace it
automatically. No production deployment or automatic orphan deletion.
