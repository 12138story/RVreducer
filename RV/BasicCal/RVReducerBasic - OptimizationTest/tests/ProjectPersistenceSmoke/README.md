# Project persistence smoke verification

Run this Windows/WPF integration check on an STA thread. It creates the real
MainWindow without showing it, exercises the same RestoreProjectData operation
used by the Open button, and calls the real project serializer and loader.

Build with `dotnet build tests/ProjectPersistenceSmoke/ProjectPersistenceSmoke.csproj`.
Run `ProjectPersistenceSmoke.exe` from its output directory. Optional arguments
are existing JSON project paths to import. The app's native DLL dependencies must
be available as in a normal application deployment.

Checks cover null/omitted shaft data, parameter restoration, preservation of an
existing shaft during parameter-only import, shaft-containing projects, legacy
files with no page dictionary, and preservation of the previous project on both
validation and file-replacement failures. Verification files are kept in the
executable directory's `verification` subfolder.
