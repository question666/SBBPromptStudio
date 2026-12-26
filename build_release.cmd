@echo off
setlocal
pushd "%~dp0"
echo Building SBB Prompt Studio v2.0.9 single-file EXE...
dotnet publish SBBPromptStudioApp.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish_single
if errorlevel 1 (
  echo BUILD FAILED
  popd & exit /b 1
)
echo BUILD OK: %CD%\publish_single\SBBPromptStudio.exe
popd






