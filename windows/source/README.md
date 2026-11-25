# Windows source archive upload

Place the unchanged source archive at:

`windows/source/AMPLIFiRemoteTest-v1.5.7-net48-source.zip`

After it is committed to the integration branch, the Windows build workflow will extract it, restore NuGet packages and compile the .NET Framework 4.8 project on a Windows runner.

Expected archive SHA-256 should be recorded in the migration notes after upload. Do not upload firmware, proprietary Line 6 application binaries, credentials, or unrelated captures here.
