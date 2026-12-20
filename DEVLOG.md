# CrossCrease launcher development log

## 2026-12-20 · NHL 17 US update package check

Built launcher revisions 7d999d1 and 4016428 with build.ps1 and called
Ps4Package.Inspect, the first check in PkgInstall.cs. The installed base
param.sfo identified CUSA04326 01.00. The existing 01.08 folder was untouched.

The [US listing](https://orbispatches.com/CUSA04326?v=01.08) linked two
PlayStation pieces for the full patch. The host failed HTTPS hostname
validation. For this isolated read-only check both HTTP downloads matched
the SHA-1 values on the HTTPS listing. No downloaded code ran.

Both builds reported piece 0 as incomplete and piece 1 as lacking a PKG
header. Joined in order, the 5,188,222,976-byte file reported CUSA04326,
01.08, category gp, IsUpdate true and IsDeltaUpdate false. Both returned
"This package uses protection CrossCrease can't unpack." before extraction.
Joining solves the split file issue only. Keep the existing compatible
package requirement. EU and delta packages were not tested.
