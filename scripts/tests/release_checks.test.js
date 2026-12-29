'use strict';
// A release is published only when CI, CodeQL and Security are green on its commit (release.yml, job checks, which
// runs scripts\wait_commit_checks.ps1). The script runs here with a fake `gh`: no network.
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const fs = require('node:fs');
const path = require('node:path');
const root = path.join(__dirname, '..', '..');
const read = (...parts) => fs.readFileSync(path.join(root, ...parts), 'utf8').replace(/\r\n/g, '\n');
const script = path.join(root, 'scripts', 'wait_commit_checks.ps1');

const run = (status, conclusion = null, id = 1) => ({ id, status, conclusion, html_url: `https://example.test/${id}` });
const green = [run('completed', 'success')];

// answers: for each workflow, the successive answers of the API (the last one is repeated); a string is a gh failure.
function wait(answers, startMinutes, timeoutMinutes) {
    const command = `
        $answers = $env:FAKE_ANSWERS | ConvertFrom-Json -AsHashtable
        $calls = @{}
        function gh {
            if ($args[1] -notmatch '^repos/owner/repo/actions/workflows/(?<file>[^/]+)/runs\\?head_sha=abc&') { throw "Unexpected call: $args" }
            $file = $Matches.file; $list = @($answers[$file]); $n = [int]$calls[$file]; $calls[$file] = $n + 1
            $answer = $list[[Math]::Min($n, $list.Count - 1)]
            $global:LASTEXITCODE = [int]($answer -is [string])
            if ($answer -is [string]) { $answer } else { $answer | ConvertTo-Json -Depth 5 }
        }
        & $env:SCRIPT_UNDER_TEST -Repository owner/repo -Commit abc -PollSeconds 0.01 -StartMinutes ${startMinutes} -TimeoutMinutes ${timeoutMinutes}
        exit $LASTEXITCODE`;
    const all = { 'ci.yml': [green], 'codeql.yml': [green], 'security.yml': [green], ...answers };
    const fake = Object.fromEntries(Object.entries(all).map(([file, list]) =>
        [file, list.map(answer => (typeof answer === 'string' ? answer : { workflow_runs: answer }))]));
    const result = spawnSync('pwsh', ['-NoProfile', '-NonInteractive', '-Command', command], {
        encoding: 'utf8', timeout: 60000, windowsHide: true,
        env: { ...process.env, FAKE_ANSWERS: JSON.stringify(fake), SCRIPT_UNDER_TEST: script }
    });
    assert.ifError(result.error);
    return { code: result.status, text: result.stdout + result.stderr };
}
function refused(result, ...patterns) {
    assert.equal(result.code, 1, result.text);
    for (const pattern of patterns) assert.match(result.text, pattern);
}

let result = wait({}, 5, 5);
assert.equal(result.code, 0, result.text);
// Not started yet, then running, then green; an outage of the API is asked again.
result = wait({ 'ci.yml': [[], [run('in_progress')], 'gh: Bad Gateway (HTTP 502)', green] }, 5, 5);
assert.equal(result.code, 0, result.text);
// The latest run of a workflow counts, whatever the order of the answer.
result = wait({ 'ci.yml': [[run('completed', 'success', 7), run('completed', 'failure', 3)]] }, 5, 5);
assert.equal(result.code, 0, result.text);
refused(wait({ 'ci.yml': [[run('completed', 'success', 3), run('completed', 'failure', 7)]] }, 5, 5), /::error::ci\.yml: failure/);
refused(wait({ 'codeql.yml': [[run('completed', 'cancelled')]] }, 5, 5), /::error::codeql\.yml: cancelled/);
// No deadlock: a workflow that never ran, one that never ends, a refused request.
refused(wait({ 'security.yml': [[]] }, 0, 5), /never ran on this commit/, /::error::security\.yml: no run on abc/);
refused(wait({ 'ci.yml': [[run('queued')]] }, 5, 0), /did not finish in time/, /::error::ci\.yml: queued/);
refused(wait({ 'ci.yml': ['gh: Not Found (HTTP 404)'] }, 5, 5), /::error::ci\.yml: .*HTTP 404/);

// Before the push: only "release not found" says the version is free, never an outage of GitHub.
function ready(code, answer) {
    const command = `
        function gh { $global:LASTEXITCODE = ${code}; '${answer}' }
        function git { }
        try { & $env:SCRIPT_UNDER_TEST } catch { $_.Exception.Message; exit 1 }
        exit 0`;
    const result = spawnSync('pwsh', ['-NoProfile', '-NonInteractive', '-Command', command], {
        encoding: 'utf8', timeout: 60000, windowsHide: true,
        env: { ...process.env, SCRIPT_UNDER_TEST: path.join(root, 'scripts', 'tag_release.ps1') }
    });
    assert.ifError(result.error);
    return { code: result.status, text: result.stdout + result.stderr };
}
result = ready(1, 'release not found');
assert.equal(result.code, 0, result.text);
assert.match(result.text, /is ready: push main/);
refused(ready(1, 'proxyconnect tcp: connection refused'), /could not be asked.*proxyconnect/);
refused(ready(0, '{"tagName":"v"}'), /already exists/);

// Windows PowerShell 5.1 turns the first error line of gh into an exception: both scripts refuse to start there.
for (const file of ['tag_release.ps1', 'wait_commit_checks.ps1']) assert.match(read('scripts', file), /^#Requires -Version 7$/m, file);

// The workflows awaited exist and run on every push to main; publish needs the job, which can only read.
const awaited = read('scripts', 'wait_commit_checks.ps1').match(/\$Workflows = @\(([^)]*)\)/)[1].match(/[\w-]+\.yml/g);
assert.deepEqual(awaited, ['ci.yml', 'codeql.yml', 'security.yml']);
for (const file of awaited) {
    assert.match(read('.github', 'workflows', file), /^on:\n {2}push:\n {4}branches: \[main\]\n(?! {4}paths)/m, `${file} runs on every push to main`);
}
const release = read('.github', 'workflows', 'release.yml');
const job = name => (release.match(new RegExp(`^  ${name}:\\n(?:(?: {4}.*)?\\n)+`, 'm')) || [''])[0];
assert.match(job('publish'), /^ {4}needs: \[check, build, checks\]$/m);
assert.match(job('checks'), /run: \.\/scripts\/wait_commit_checks\.ps1$/m);
assert.match(job('checks'), /^ {4}permissions:\n {6}actions: read\n {6}contents: read\n {4}\w/m);
console.log('PASS a release waits for CI, CodeQL and Security of its commit');
