# What NexusWpp writes in its log from a given moment, for the benchmarks (dot-sourced). By position, not by date: the
# lines are dated to the second, and the previous instance may write in the second a run starts.
function Get-LogMark([string]$Path) {
    $log = Get-Item -LiteralPath $Path -ErrorAction SilentlyContinue
    $old = Get-Item -LiteralPath "$Path.old" -ErrorAction SilentlyContinue
    [pscustomobject]@{ Path = $Path; Length = [long]$log.Length; Old = "$($old.Length) $($old.LastWriteTimeUtc.Ticks)" }
}

function Read-LogSince($Mark) {
    # Without the log, zero errors would be reported whatever happened.
    if (!(Test-Path -LiteralPath $Mark.Path)) { throw "Log not found: $($Mark.Path)" }
    # Rotated since (Program.AppendLog): the marked file is now the .old one, and the current one is all new.
    $rotated = (Get-LogMark $Mark.Path).Old -ne $Mark.Old
    foreach ($part in @(if ($rotated) { , @("$($Mark.Path).old", $Mark.Length) ; , @($Mark.Path, 0) } else { , @($Mark.Path, $Mark.Length) })) {
        $stream = [IO.FileStream]::new((Convert-Path -LiteralPath $part[0]), 'Open', 'Read', 'ReadWrite, Delete')
        try {
            [void]$stream.Seek($part[1], 'Begin')
            $reader = [IO.StreamReader]::new($stream)
            while ($null -ne ($line = $reader.ReadLine())) { $line }
        } finally { $stream.Dispose() }
    }
}
