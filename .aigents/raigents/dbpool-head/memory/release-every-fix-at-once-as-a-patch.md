---
name: release-every-fix-at-once-as-a-patch
description: "Never hold a DbPool fix back for a bigger release; have it fixed and released at once as a small patch release, however rare or harmless the bug"
metadata:
  node_type: memory
  type: feedback
  originSessionId: 9c0c777d-bb2d-4427-a64a-874f43789e07
  modified: 2026-12-24T18:46:26.889Z
---

When a bug in DbPool is found and its fix is clear, have it fixed and push out a small patch release at once. Don't
open a topic that says the fix waits for the next release.

**Why:** Magnus, 2026-12-24, on
[Cancelling a PostgreSQL connection open can look like a failure in DbPool](cloyt:topic?id=b9d7c829667a405292debe82e5e54b15),
which I had opened to say that the fix was too rare and harmless to deserve a release of its own: "Please don't hold fixes for not being
'deserving' enough. Topics hanging around waiting to be allowed past together with sufficiently 'deserving' fixes is not
helpful to me. Just push out a small patch release. Clients that don't need it don't have to upgrade."

**How to apply:** raise the patch number, not the minor. Tell the consumers' heads what it fixes, so that they can skip it. A topic is
for what needs something from Magnus, such as a decision about the design.
