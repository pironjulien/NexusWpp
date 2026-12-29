'use strict';
// benchmark_nexuswpp.ps1 counts the errors of its own run only, in a log NexusWpp may rotate meanwhile. The script runs here
// with fake process commands: nothing is started, stopped or measured.
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const fs = require('node:fs');
const path = require('node:path');
const root = path.join(__dirname, '..', '..');
const folder = path.join(root, 'work', 'tests', `benchmark-${process.pid}`);
const log = path.join(folder, 'webview_debug.log');
const error = '[2026-12-29 12:00:00] ERROR: x\r\n';

function errorsCounted(before, during) {
    fs.rmSync(folder, { recursive: true, force: true });
    fs.mkdirSync(folder, { recursive: true });
    for (const [file, text] of Object.entries(before)) fs.writeFileSync(log + file, text);
    const command = `
        function Get-Process { }
        function Get-CimInstance { }
        function Stop-Process { }
        function Start-Sleep { }
        function Start-Process { ${during} }
        $log = $env:LOG_UNDER_TEST
        (& $env:SCRIPT_UNDER_TEST -AppPath $log -LogPath $log -DurationSeconds 0).Summary.TotalErrorsRecent`;
    const result = spawnSync('pwsh', ['-NoProfile', '-NonInteractive', '-Command', command], {
        encoding: 'utf8', timeout: 60000, windowsHide: true,
        env: { ...process.env, LOG_UNDER_TEST: log, ERROR_LINE: error, SCRIPT_UNDER_TEST: path.join(root, 'scripts', 'benchmark_nexuswpp.ps1') }
    });
    assert.ifError(result.error);
    assert.equal(result.status, 0, result.stdout + result.stderr);
    return result.stdout.trim();
}
const write = '[IO.File]::AppendAllText($log, $env:ERROR_LINE)';
// The previous instance's last lines may carry the very second the run starts in.
const now = new Date(Date.now() + 5000), two = value => String(value).padStart(2, '0');
const late = `[${now.getFullYear()}-${two(now.getMonth() + 1)}-${two(now.getDate())} ${two(now.getHours())}:${two(now.getMinutes())}:${two(now.getSeconds())}] ERROR: previous instance\r\n`;
try {
    assert.equal(errorsCounted({ '': late }, write), '1', 'an error of the previous instance is not counted');
    assert.equal(errorsCounted({ '': late, '.old': error }, `${write}; Move-Item $log "$log.old" -Force; ${write}`), '2', 'a rotated log is read in both files');
} finally { fs.rmSync(folder, { recursive: true, force: true }); }
console.log('PASS the benchmark counts the errors of its own run, through a log rotation');
