// Minimalny odbiornik SMTP + API zgodne z podzbiorem Mailpit (GET /api/v1/messages, GET /api/v1/message/{id}, DELETE /api/v1/messages).
// Dla e2e bez Dockera: scripts/e2e-local.sh uruchamia go zamiast Mailpit. Tylko pętla zwrotna; wiadomości w pamięci.
// Użycie: node smtp-sink.mjs [portSmtp=1025] [portHttp=8025]
import http from 'node:http';
import net from 'node:net';

const [smtpPort, httpPort] = [Number(process.argv[2] ?? 1025), Number(process.argv[3] ?? 8025)];
/** @type {{ID: string, To: {Address: string}[], Subject: string, Text: string}[]} */
const wiadomosci = [];

function dekoduj(surowa) {
  const [naglowki, ...reszta] = surowa.split(/\r?\n\r?\n/);
  let tresc = reszta.join('\n\n');
  const kodowanie = /content-transfer-encoding:\s*(\S+)/i.exec(naglowki)?.[1]?.toLowerCase();
  if (kodowanie === 'quoted-printable') {
    tresc = tresc
      .replace(/=\r?\n/g, '')
      .replace(/=([0-9A-F]{2})/gi, (_, h) => String.fromCharCode(parseInt(h, 16)));
  } else if (kodowanie === 'base64') {
    tresc = Buffer.from(tresc.replace(/\s+/g, ''), 'base64').toString('utf8');
  }
  const temat = /^subject:\s*(.*)$/im.exec(naglowki)?.[1] ?? '';
  return { temat, tresc };
}

net
  .createServer((sock) => {
    let dane = false;
    let bufor = '';
    let od = '';
    const adresaci = [];
    sock.write('220 sink ESMTP\r\n');
    sock.on('data', (chunk) => {
      bufor += chunk.toString('latin1');
      for (;;) {
        if (dane) {
          const koniec = bufor.indexOf('\r\n.\r\n');
          if (koniec < 0) return;
          const surowa = bufor.slice(0, koniec).replace(/\r\n\.\./g, '\r\n.');
          bufor = bufor.slice(koniec + 5);
          dane = false;
          const { temat, tresc } = dekoduj(Buffer.from(surowa, 'latin1').toString('utf8'));
          wiadomosci.unshift({
            ID: String(Date.now()) + wiadomosci.length,
            To: adresaci.splice(0).map((Address) => ({ Address })),
            Subject: temat,
            Text: tresc,
          });
          sock.write('250 OK\r\n');
          continue;
        }
        const nl = bufor.indexOf('\r\n');
        if (nl < 0) return;
        const linia = bufor.slice(0, nl);
        bufor = bufor.slice(nl + 2);
        const cmd = linia.slice(0, 4).toUpperCase();
        if (cmd === 'EHLO' || cmd === 'HELO') sock.write('250-sink\r\n250 8BITMIME\r\n');
        else if (cmd === 'MAIL') {
          od = linia;
          sock.write('250 OK\r\n');
        } else if (cmd === 'RCPT') {
          adresaci.push(/<([^>]*)>/.exec(linia)?.[1] ?? '');
          sock.write('250 OK\r\n');
        } else if (cmd === 'DATA') {
          dane = true;
          sock.write('354 go\r\n');
        } else if (cmd === 'QUIT') {
          sock.end('221 bye\r\n');
        } else sock.write('250 OK\r\n');
      }
    });
    sock.on('error', () => undefined);
    void od;
  })
  .listen(smtpPort, '127.0.0.1');

http
  .createServer((req, res) => {
    const url = new URL(req.url ?? '/', 'http://x');
    res.setHeader('content-type', 'application/json');
    if (req.method === 'DELETE') {
      wiadomosci.length = 0;
      res.end('{}');
    } else if (url.pathname === '/api/v1/messages') {
      res.end(JSON.stringify({ messages: wiadomosci.map(({ Text, ...m }) => m) }));
    } else if (url.pathname.startsWith('/api/v1/message/')) {
      const m = wiadomosci.find((w) => w.ID === url.pathname.split('/').pop());
      res.statusCode = m ? 200 : 404;
      res.end(JSON.stringify(m ?? {}));
    } else {
      res.statusCode = 404;
      res.end('{}');
    }
  })
  .listen(httpPort, '127.0.0.1');
