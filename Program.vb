Imports System.Threading
Imports System.Windows.Forms

Public Module Program

    <STAThread>
    Public Sub Main()
#If NET6_0_OR_GREATER Then
        Application.SetHighDpiMode(HighDpiMode.SystemAware)
#End If
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)

        Dim createdNew As Boolean
        Using mutex As New Mutex(True, "DockedNotes.SingleInstance.v1", createdNew)
            Dim wake As New EventWaitHandle(False, EventResetMode.AutoReset, "DockedNotes.Wake.v1")

            ' A second launch just wakes the running instance instead of fighting over the files.
            If Not createdNew Then
                wake.Set()
                Return
            End If

            ' Protected notes: ask for the password (password lock) and check the notes can be
            ' opened before anything is loaded. False = quit without touching any file.
            If Not NoteCrypto.Startup(AppTheme.Find(AppSettings.Load().ThemeName)) Then Return

            Dim form As New DockedNoteForm()
            Dim listener As New Thread(
                Sub()
                    Do While wake.WaitOne()
                        Try
                            If form.IsDisposed Then Exit Do
                            If form.IsHandleCreated Then form.BeginInvoke(New Action(AddressOf form.ShowNote))
                        Catch ex As Exception
                            Exit Do
                        End Try
                    Loop
                End Sub)
            listener.IsBackground = True
            listener.Start()

            Application.Run(form)

            NoteCrypto.CleanExportCopies()

        End Using
    End Sub

End Module
