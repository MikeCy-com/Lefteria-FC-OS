# Training Hub quiet hours in the app

Academy players and paid Fans edit quiet hours under their own educational notification preference in Training Hub. The control appears only for an already confirmed opted-in browser device and reads and writes through that role's private device-bound API. It does not subscribe the browser, request notification permission, or send notifications.

An unset schedule can suggest 19:30–08:00, with Asia/Nicosia presented as a time-zone choice. Nothing is saved until the learner selects a time zone and chooses Save. The backend checks the local time window, including overnight and daylight-saving transitions. Clearing the schedule leaves consent unchanged but pauses outbound delivery until configured again. Turning notifications off stays separate and does not depend on the quiet-hours API being available.

The app discards private settings and pending replies when the device or authenticated role changes, when access is revoked, or when the app is hidden. There is no local or offline storage for these settings. The Academy/Fan APIs remain separately gated and default-off; an unavailable API does not prevent withdrawal. No sender, provider configuration, production activation or staging rollout is included.
