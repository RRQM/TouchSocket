const { spawn } = require('node:child_process');
const path = require('node:path');
const assert = require('node:assert/strict');
const markers = [
  'MEMORY_ENDIAN_GROWTH_HOLD_COPY_BOUNDS',
  'SERIALIZATION_NULL_LARGE_GENERATED_PACKAGE',
  'DI_SCOPES_DISPOSAL_EXTERNAL_PROVIDER_LOG_FILTER',
  'PLUGIN_ORDER_STOP_REMOVE_EXCEPTION_SCOPE',
  'ADAPTER_SPLITS_MULTI_MESSAGE_BUILD_LIMIT_SINGLE_OWNER',
  'ADAPTER_CACHE_TIMEOUT_REQUIRES_RETAINED_BYTES',
  'WAITING_MATCH_UNMATCHED_REPORT_FILTER_EXCEPTION',
  'WAITING_TIMEOUT_CANCEL_SERIAL_REQUESTS_DISCONNECT',
  'RPC_REGISTRATION_RAW_AND_GENERATED_PROXY',
  'FILEPOOL_POSITIONS_AND_FINAL_RELEASE',
  'MESSENGER_UNREGISTER_PROPERTY_DYNAMIC_CONSOLE',
];
const child = spawn('dotnet', [path.join(__dirname, 'bin/Debug/net10.0/FoundationsConsoleApp.dll')],
  { windowsHide: true, stdio: 'pipe' });
let output = '';
let expired = false;
child.stdout.setEncoding('utf8');
child.stderr.setEncoding('utf8');
child.stdout.on('data', data => { output += data; });
child.stderr.on('data', data => { output += data; });
const timer = setTimeout(() => { expired = true; child.kill(); }, 45000);
child.on('error', error => { clearTimeout(timer); console.error(error); process.exitCode = 1; });
child.on('close', code => {
  clearTimeout(timer);
  try {
    assert.equal(expired, false, 'B2 验证超过 45 秒');
    assert.equal(code, 0, output);
    for (const marker of markers) assert.equal(output.split('PASS ' + marker).length - 1, 1, marker);
    assert.match(output, /B2_ALL_PASS/);
    console.log(output);
    console.log('PASS B2_RUNNER_11_GROUPS_AND_PROCESS_EXIT');
  } catch (error) { console.error(error); console.error(output); process.exitCode = 1; }
});
