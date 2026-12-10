namespace WinTechOptimizer.Services;

public static class DnsService
{
    public static (bool Success, string Message) SetDnsForActiveAdapters(string primary, string secondary, string label)
    {
        var script = string.IsNullOrWhiteSpace(primary)
            ? @"
Get-NetAdapter | Where-Object { $_.Status -eq 'Up' } | ForEach-Object {
    Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ResetServerAddresses
}
ipconfig /flushdns | Out-Null
"
            : $@"
Get-NetAdapter | Where-Object {{ $_.Status -eq 'Up' }} | ForEach-Object {{
    Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ServerAddresses ('{primary}','{secondary}')
}}
ipconfig /flushdns | Out-Null
";
        var (code, _, err) = SystemCommandHelper.RunPowerShell(script, 15_000);
        return code == 0
            ? (true, $"DNS set to {label} ({(string.IsNullOrWhiteSpace(primary) ? "DHCP" : $"{primary}, {secondary}")})")
            : (false, $"Failed to set DNS: {err}");
    }
}
