# Football IQ keyboard focus during play

The movement controls stay focusable during the short game cooldown. An arrow press made while movement is unavailable neither adds a command nor scrolls the page. A new deliberate press works after the cooldown without tabbing back to the control. Submission, expiry, server verification, and the game rules are unchanged.

The browser regression mounts the real pitch with a synthetic scenario over loopback. On the original component, the first arrow moved the player but the native disabled state dropped focus, so the second arrow was ignored. The regression uses actual keyboard input and a controlled clock to check focus, blocked input, and movement after recovery without waiting on wall-clock timing. It does not authenticate a live player, send a result to a server, or activate any feature.

When the finished pitch removes the focused movement or pass control, focus moves to the completion heading. Tab then reaches Confirm, and only the player's explicit activation submits the attempt. The handoff does not take focus from other controls or from a hidden or expired run. The same browser audit checks the completion transition using synthetic commands and a local stand-in for submission.

Pass targets now stay focusable during flight and when the focused recipient becomes the ball carrier. They announce their unavailable state and ignore activation until a pass is legal; the current carrier cannot pass to themself. Normal Tab or Shift+Tab reaches a different teammate. At 390 and 1280 pixels, the loopback Chromium audit verifies two deliberate passes, no in-flight or self-pass command, no automatic submission, and terminal focus handoff from a disappearing pass target.
