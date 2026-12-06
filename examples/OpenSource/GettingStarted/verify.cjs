const { spawn } = require('node:child_process');
const net = require('node:net');
const path = require('node:path');
const assert = require('node:assert/strict');
const { createFixture } = require('./modbus-fixture.cjs');

const root = __dirname;
function launch(name, args = []) {
  const file = path.join(root, name, 'bin/Debug/net10.0', name + '.dll');
  const child = spawn('dotnet', [file, ...args], { windowsHide: true, stdio: 'pipe' });
  let output = '';
  child.stdout.on('data', data => { output += data.toString(); });
  child.stderr.on('data', data => { output += data.toString(); });
  const timer = setTimeout(() => child.kill(), 25000);
  const done = new Promise((resolve, reject) => {
    child.on('error', reject);
    child.on('close', code => { clearTimeout(timer); resolve({ code, output }); });
  });
  return { child, done, output: () => output };
}
async function ready(process, marker) {
  const deadline = Date.now() + 10000;
  while (Date.now() < deadline) {
    const match = process.output().match(new RegExp(marker + ' (\\d+)'));
    if (match) return Number(match[1]);
    if (process.child.exitCode !== null) throw new Error(process.output());
    await new Promise(resolve => setTimeout(resolve, 50));
  }
  throw new Error(`等待 ${marker} 超时：${process.output()}`);
}
async function reserve(port = 0) {
  const socket = net.createServer();
  await new Promise((resolve, reject) => {
    socket.once('error', reject);
    socket.listen(port, '127.0.0.1', resolve);
  });
  const actual = socket.address().port;
  return { port: actual, close: () => new Promise(resolve => socket.close(resolve)) };
}
async function main() {
  const server = launch('FirstMessageServer', ['0']);
  let port;
  try {
    port = await ready(server, 'TCP_READY');
    const client = await launch('FirstMessageClient', [String(port)]).done;
    assert.equal(client.code, 0, client.output);
    assert.match(client.output, /TCP_PASS/);
    const conflict = await launch('FirstMessageServer', [String(port)]).done;
    assert.notEqual(conflict.code, 0, '端口冲突必须失败');
    assert.match(conflict.output, /TCP_SERVER_ERROR/);
    console.log('PASS TCP_UTF8_ECHO_AND_PORT_CONFLICT');
  } finally {
    server.child.stdin.end('\n');
    const stopped = await server.done;
    assert.equal(stopped.code, 0, stopped.output);
    assert.match(stopped.output, /TCP_STOPPED/);
  }
  const released = await reserve(port);
  await released.close();
  const refused = await launch('FirstMessageClient', [String(port)]).done;
  assert.notEqual(refused.code, 0, '没有服务端时连接必须失败');
  assert.match(refused.output, /TCP_CLIENT_ERROR/);
  console.log('PASS TCP_CONNECTION_REFUSED_AND_PORT_RELEASED');
  const http = await launch('HttpQuickStart', ['--verify']).done;
  assert.equal(http.code, 0, http.output);
  assert.match(http.output, /HTTP_PASS/);
  console.log('PASS HTTP_200_BODY_AND_404');
  const fixture = createFixture();
  await new Promise((resolve, reject) => {
    fixture.server.once('error', reject);
    fixture.server.listen(0, '127.0.0.1', resolve);
  });
  try {
    const modbus = await launch('ModbusMasterQuickStart', [String(fixture.server.address().port)]).done;
    assert.equal(modbus.code, 0, modbus.output);
    assert.match(modbus.output, /MODBUS_MASTER_PASS slave=1 address=0 value=1234/);
    console.log('PASS MODBUS_TCP_FC6_FC3_WITH_LOCAL_FIXTURE');
  } finally {
    await fixture.close();
  }
}
main().catch(error => { console.error(error); process.exitCode = 1; });
