param([string]$App = "$PSScriptRoot\..\Freehand\bin\Release\net10.0-windows\Freehand.Windows.exe")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
$p = Start-Process $App -PassThru
try {
    $null = $p.WaitForInputIdle(10000)
    $deadline = (Get-Date).AddSeconds(10)
    do {
        $p.Refresh()
        if ($p.HasExited) { throw "App quit at startup ($($p.ExitCode))" }
        if ($p.MainWindowHandle -ne 0) { break }
        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)
    $root = [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
    $scope = [System.Windows.Automation.TreeScope]::Descendants
    function Control($id) {
        $condition = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
        $root.FindFirst($scope, $condition)
    }
    $inputBox = Control 'Input'
    $send = Control 'Send'
    if (!$inputBox -or !$send -or $send.Current.IsEnabled) { throw 'Unexpected initial composer state' }
    $inputBox.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('Offline draft')
    if (!$send.Current.IsEnabled) { throw 'Typing did not enable Send' }
    (Control 'NewButton').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $deadline = (Get-Date).AddSeconds(3)
    while ($send.Current.IsEnabled -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 50 }
    if ($send.Current.IsEnabled) { throw 'New conversation did not clear the composer' }
    'PASS: native window, editable composer and new conversation (no model call)'
} finally {
    if (!$p.HasExited) {
        $null = $p.CloseMainWindow()
        if (!$p.WaitForExit(3000)) { $p.Kill() }
    }
}
