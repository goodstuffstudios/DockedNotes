Imports Microsoft.Win32
Imports System.Windows.Forms

''' <summary>
''' "Start with Windows" via the per-user Run key (HKCU, no admin rights needed).
''' The entry passes /startup so the app can launch quietly without stealing focus.
''' </summary>
Friend NotInheritable Class StartupManager

    Private Sub New()
    End Sub

    Friend Const StartupArgument As String = "/startup"

    Private Const RunKeyPath As String = "Software\Microsoft\Windows\CurrentVersion\Run"
    Private Const ValueName As String = "DockedNotes"
    Private Const OldValueName As String = "EdgeNotes"

    Private Shared Function ExePath() As String
#If NET6_0_OR_GREATER Then
        Return If(Environment.ProcessPath, Application.ExecutablePath)
#Else
        Return Application.ExecutablePath
#End If
    End Function

    Private Shared Function BuildCommand() As String
        Return """" & ExePath() & """ " & StartupArgument
    End Function

    Friend Shared Function IsEnabled() As Boolean
        Try
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, False)
                Return key IsNot Nothing AndAlso key.GetValue(ValueName) IsNot Nothing
            End Using
        Catch ex As Exception
            Return False
        End Try
    End Function

    Friend Shared Sub SetEnabled(enable As Boolean)
        Using key As RegistryKey = Registry.CurrentUser.CreateSubKey(RunKeyPath)
            If enable Then
                key.SetValue(ValueName, BuildCommand(), RegistryValueKind.String)
            Else
                key.DeleteValue(ValueName, False)
            End If
        End Using
    End Sub

    ''' <summary>If startup is on but the exe was moved or updated, re-point the entry.</summary>
    Friend Shared Sub Refresh()
        Try
            ' Migrate the entry written by the old DockedNotes name.
            Dim hadOld As Boolean = False
            Using key As RegistryKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, True)
                If key IsNot Nothing AndAlso key.GetValue(OldValueName) IsNot Nothing Then
                    hadOld = True
                    key.DeleteValue(OldValueName, False)
                End If
            End Using
            If hadOld OrElse IsEnabled() Then SetEnabled(True)
        Catch ex As Exception
            ' Policy may block registry writes; ignore.
        End Try
    End Sub

    Friend Shared Function IsStartupLaunch() As Boolean
        For Each a As String In Environment.GetCommandLineArgs()
            If String.Equals(a, StartupArgument, StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Return False
    End Function

End Class
