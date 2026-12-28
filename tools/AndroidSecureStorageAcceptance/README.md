# Android encrypted-storage acceptance

This isolated package exercises the same MAUI 10.0.110 encrypted-storage API and
R8 `private-members` configuration as the Play app. It links the production JNI
field-preservation rules. It never reads Aurora's private data or Google accounts.

Publish Release for android-arm64 with Java 21. Install the signed APK on the test
device. Launch `com.auroralights.securestorageacceptance/.MainActivity` with string
extra `phase=write`; check `files/write.json` in its external app directory. Force
stop this test package, then launch with `phase=read-delete` and check that report.
Both reports must say `passed: true`. The test covers JNI inset fields, encrypted
write/read, persistence across a process restart, and removal. Collect the reports
and uninstall only this test package afterward.

For reproducing the R8 regression, publish from a clean intermediate directory
with `AcceptanceOmitFieldKeeps=true`. This option affects only the isolated test
project. Do not use it for release acceptance.

This is a focused runtime check, not a substitute for testing the exact Play
installation, Google authorization, or cloud save/load.
