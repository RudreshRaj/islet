# Asks a running Islet to quit so it can hand the taskbar back to Windows; force-stops it after 5 s.
Add-Type -Namespace Islet -Name Native -MemberDefinition @'
[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string name);
[DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
'@
$hwnd = [Islet.Native]::FindWindow('Islet.Island', $null)
if ($hwnd -ne [IntPtr]::Zero) { [void][Islet.Native]::PostMessage($hwnd, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) }
$deadline = (Get-Date).AddSeconds(5)
while ((Get-Process Islet -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 200
}
Get-Process Islet -ErrorAction SilentlyContinue | Stop-Process -Force
