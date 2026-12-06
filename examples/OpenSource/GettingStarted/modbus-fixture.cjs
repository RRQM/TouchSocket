// 仅供入门回环验证：一个保持寄存器，支持 FC6/FC3；不是完整 Modbus 从站。
const net = require('node:net');
function createFixture() {
  let register = 0;
  const sockets = new Set();
  const server = net.createServer(socket => {
    sockets.add(socket);
    socket.on('close', () => sockets.delete(socket));
    socket.on('error', () => {});
    let pending = Buffer.alloc(0);
    socket.on('data', chunk => {
      pending = Buffer.concat([pending, chunk]);
      while (pending.length >= 7) {
        const length = pending.readUInt16BE(4);
        if (length < 2 || length > 254) { socket.destroy(); return; }
        const size = 6 + length;
        if (pending.length < size) return;
        const frame = pending.subarray(0, size);
        pending = pending.subarray(size);
        if (frame.readUInt16BE(2) !== 0) { socket.destroy(); return; }
        const unit = frame[6], fn = frame[7];
        let pdu;
        if (frame.length !== 12 || unit !== 1 || frame.readUInt16BE(8) !== 0) {
          pdu = Buffer.from([fn | 0x80, 2]);
        } else if (fn === 6) {
          register = frame.readUInt16BE(10);
          pdu = Buffer.from(frame.subarray(7));
        } else if (fn === 3 && frame.readUInt16BE(10) === 1) {
          pdu = Buffer.from([3, 2, register >> 8, register & 255]);
        } else {
          pdu = Buffer.from([fn | 0x80, 1]);
        }
        const header = Buffer.from(frame.subarray(0, 7));
        header.writeUInt16BE(pdu.length + 1, 4);
        socket.write(Buffer.concat([header, pdu]));
      }
    });
  });
  return { server, close: () => new Promise(resolve => {
    for (const socket of sockets) socket.destroy();
    server.close(resolve);
  }) };
}
module.exports = { createFixture };
if (require.main === module) {
  const fixture = createFixture();
  fixture.server.on('error', error => { console.error(error.message); process.exitCode = 1; });
  fixture.server.listen(Number(process.argv[2] || 15020), '127.0.0.1', () => {
    console.log(`MODBUS_FIXTURE_READY ${fixture.server.address().port}; press Enter to stop`);
  });
  process.stdin.resume();
  process.stdin.once('data', async () => { await fixture.close(); process.stdin.pause(); });
}
