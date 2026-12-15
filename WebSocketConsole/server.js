const http = require('http');
const crypto = require('crypto');
const fs = require('fs');
const path = require('path');

const PORT = Number(process.env.PORT || 8080);
const INDEX_HTML_PATH = path.join(__dirname, 'index.html');
const WS_GUID = '258EAFA5-E914-47DA-95CA-C5AB0DC85B11';

const clients = new Set();
let latestAvatarListPayload = null;

function createFrame(opcode, payloadBuffer) {
  const length = payloadBuffer.length;
  let header;

  if (length < 126) {
    header = Buffer.alloc(2);
    header[0] = 0x80 | opcode;
    header[1] = length;
  } else if (length < 65536) {
    header = Buffer.alloc(4);
    header[0] = 0x80 | opcode;
    header[1] = 126;
    header.writeUInt16BE(length, 2);
  } else {
    header = Buffer.alloc(10);
    header[0] = 0x80 | opcode;
    header[1] = 127;
    header.writeBigUInt64BE(BigInt(length), 2);
  }

  return Buffer.concat([header, payloadBuffer]);
}

function sendText(client, text) {
  if (!client.socket.writable) return;
  client.socket.write(createFrame(0x1, Buffer.from(text, 'utf8')));
}

function broadcast(sender, text) {
  for (const client of clients) {
    if (client !== sender && client.socket.writable) {
      sendText(client, text);
    }
  }
}

function parseFrames(client, chunk) {
  client.buffer = Buffer.concat([client.buffer, chunk]);

  while (client.buffer.length >= 2) {
    const firstByte = client.buffer[0];
    const secondByte = client.buffer[1];
    const fin = (firstByte & 0x80) !== 0;
    const opcode = firstByte & 0x0f;
    const masked = (secondByte & 0x80) !== 0;
    let payloadLength = secondByte & 0x7f;
    let offset = 2;

    if (payloadLength === 126) {
      if (client.buffer.length < offset + 2) return;
      payloadLength = client.buffer.readUInt16BE(offset);
      offset += 2;
    } else if (payloadLength === 127) {
      if (client.buffer.length < offset + 8) return;
      payloadLength = Number(client.buffer.readBigUInt64BE(offset));
      offset += 8;
    }

    const maskLength = masked ? 4 : 0;
    if (client.buffer.length < offset + maskLength + payloadLength) return;

    let payload = client.buffer.subarray(offset + maskLength, offset + maskLength + payloadLength);
    if (masked) {
      const mask = client.buffer.subarray(offset, offset + 4);
      const unmasked = Buffer.alloc(payloadLength);
      for (let i = 0; i < payloadLength; i++) {
        unmasked[i] = payload[i] ^ mask[i % 4];
      }
      payload = unmasked;
    }

    client.buffer = client.buffer.subarray(offset + maskLength + payloadLength);

    if (opcode === 0x8) {
      // Close frame
      if (client.socket.writable) {
        client.socket.end(createFrame(0x8, Buffer.alloc(0)));
      }
      clients.delete(client);
      return;
    }

    if (opcode === 0x9) {
      // Ping -> Pong
      if (client.socket.writable) {
        client.socket.write(createFrame(0xA, payload));
      }
      continue;
    }

    if (opcode === 0xA) {
      // Pong
      continue;
    }

    if (opcode === 0x1 || opcode === 0x0) {
      client.fragments.push(payload);
      if (fin) {
        const message = Buffer.concat(client.fragments).toString('utf8');
        client.fragments = [];
        handleMessage(client, message);
      }
    }
  }
}

function handleMessage(sender, message) {
  console.log(`[WS] ${message}`);

  try {
    if (message.startsWith('{')) {
      const parsed = JSON.parse(message);
      if (parsed && parsed.type === 'avatars' && Array.isArray(parsed.avatars)) {
        latestAvatarListPayload = message;
      }
    }
  } catch (_) {
    // Non-JSON command text such as "MBAPPE:jump"
  }

  broadcast(sender, message);
}

const server = http.createServer((req, res) => {
  if (req.url === '/' || req.url === '/index.html') {
    fs.readFile(INDEX_HTML_PATH, (err, data) => {
      if (err) {
        res.writeHead(500, { 'Content-Type': 'text/plain; charset=utf-8' });
        res.end('Failed to load index.html');
        return;
      }
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
      res.end(data);
    });
    return;
  }

  res.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' });
  res.end('Not Found');
});

server.on('upgrade', (req, socket) => {
  const key = req.headers['sec-websocket-key'];
  if (!key) {
    socket.destroy();
    return;
  }

  const acceptKey = crypto
    .createHash('sha1')
    .update(key + WS_GUID)
    .digest('base64');

  socket.write([
    'HTTP/1.1 101 Switching Protocols',
    'Upgrade: websocket',
    'Connection: Upgrade',
    `Sec-WebSocket-Accept: ${acceptKey}`,
    '',
    ''
  ].join('\r\n'));

  const client = {
    socket,
    buffer: Buffer.alloc(0),
    fragments: []
  };

  clients.add(client);
  console.log(`[WS] Client connected (${clients.size} total)`);

  if (latestAvatarListPayload) {
    sendText(client, latestAvatarListPayload);
  }

  socket.on('data', (chunk) => parseFrames(client, chunk));
  socket.on('close', () => {
    clients.delete(client);
    console.log(`[WS] Client disconnected (${clients.size} total)`);
  });
  socket.on('error', () => {
    clients.delete(client);
  });
});

server.listen(PORT, () => {
  console.log(`BYOA WebSocket Relay & Console listening at http://localhost:${PORT} (ws://localhost:${PORT})`);
});
