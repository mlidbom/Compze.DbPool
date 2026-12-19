---
name: elevated-steps-get-a-uac-prompt
description: "When something must run elevated on this machine, run it so that Magnus gets a UAC prompt, rather than ask him to run a command in an elevated prompt"
metadata:
  node_type: memory
  type: feedback
  originSessionId: 9b09da55-5d14-4c16-99b3-e0b5eaf7640c
  modified: 2026-12-14T06:24:42.149Z
---

When a step needs elevation on this machine, such as registering a Windows service or adding a firewall rule, run it
yourself elevated, so that Magnus gets a UAC prompt to accept: `Start-Process (Get-Process -Id $PID).Path -Verb RunAs
-WindowStyle Hidden -Wait -PassThru -ArgumentList '-NoProfile', '-EncodedCommand', <base64 of the script>`, with the
script writing any failure to a file the caller reads, as its output doesn't come back. Over ssh on threadripper commands
run elevated already.

**Why:** Magnus, 2026-12-14, on the topic of the second MySQL server: "If anything needs to run elevated just run it so I
get a UAC prompt please", after I had posted a command for him to run in an elevated prompt.

**How to apply:** don't post commands for him to run elevated; run them behind a UAC prompt, saying on the topic what it
is for, so he knows what he accepts. Development commands that need elevation for some steps elevate those steps
themselves, as DbPool's `C-Install-DelayedMySqlServer` does.
