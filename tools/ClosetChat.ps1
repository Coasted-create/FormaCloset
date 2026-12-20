#requires -Version 7.0
# Adapted from Forma's local IPC client (Apache-2.0). One UTF-8 request and reply.
[CmdletBinding()]
param([string] $Request = '{"tool":"closet_status","arguments":{}}')
$ErrorActionPreference = 'Stop'
$utf8 = [Text.UTF8Encoding]::new($false,$true)
if ($Request.Length -gt 16384 -or $Request -match '[\r\n]') { throw 'Expected one request line.' }
$payload = $utf8.GetBytes($Request + [char]10)
if ($payload.Length -gt 16385) { throw 'Request too large.' }
$deadline = [Threading.CancellationTokenSource]::new(17000)
$options = [IO.Pipes.PipeOptions]::Asynchronous -bor [IO.Pipes.PipeOptions]::CurrentUserOnly
$pipe = [IO.Pipes.NamedPipeClientStream]::new('.', 'FormaCloset.Stylist.v1', [IO.Pipes.PipeDirection]::InOut,
    $options, [Security.Principal.TokenImpersonationLevel]::Identification)
try {
    [void]$pipe.ConnectAsync(1600,$deadline.Token).GetAwaiter().GetResult()
    [void]$pipe.WriteAsync($payload,0,$payload.Length,$deadline.Token).GetAwaiter().GetResult()
    $bytes = [byte[]]::new(1572864)
    $used = 0
    do {
        $n = $pipe.ReadAsync($bytes,$used,$bytes.Length-$used,$deadline.Token).GetAwaiter().GetResult()
        if (!$n) { throw 'Forma Closet disconnected.' }
        $lf = [Array]::IndexOf($bytes,[byte]10,$used,$n)
        $used += $n
        if ($lf -lt 0 -and $used -ge $bytes.Length) { throw 'Oversized reply.' }
    } while ($lf -lt 0)
    if ($lf+1 -ne $used) { throw 'Extra response data.' }
    return $utf8.GetString($bytes,0,$lf)
}
finally {
    $pipe.Dispose()
    $deadline.Dispose()
}
