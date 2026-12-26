Option Explicit
Dim fso, shell, dir, exePath
Set fso = CreateObject("Scripting.FileSystemObject")
Set shell = CreateObject("WScript.Shell")
dir = fso.GetParentFolderName(WScript.ScriptFullName)
exePath = fso.BuildPath(dir, "FileManagerAgent.exe")
If Not fso.FileExists(exePath) Then
  MsgBox "FileManagerAgent.exe was not found next to this script.", vbCritical, "Remote File Manager"
  WScript.Quit 1
End If
shell.CurrentDirectory = dir
shell.Run """" & exePath & """", 1, False
