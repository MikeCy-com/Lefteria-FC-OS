# Football IQ keyboard focus during movement

The movement controls stay focusable during the short game cooldown. An arrow press made while movement is unavailable neither adds a command nor scrolls the page. A new deliberate press works after the cooldown without tabbing back to the control. Pass targets, submission, expiry, server verification, and the game rules are unchanged.

The browser regression mounts the real pitch with a synthetic scenario over loopback. On the original component, the first arrow moved the player but the native disabled state dropped focus, so the second arrow was ignored. The regression uses actual keyboard input and a controlled clock to check focus, blocked input, and movement after recovery without waiting on wall-clock timing. It does not authenticate a live player, send a result to a server, or activate any feature.
