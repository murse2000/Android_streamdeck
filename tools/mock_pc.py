"""Loopback-only Flow Deck protocol fixture. Never executes PC commands.
Requires Python 3.11+, websockets >= 14 and cryptography.
"""
import os, asyncio, datetime, json, secrets, ssl, tempfile, time
from pathlib import Path
from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec
from websockets.asyncio.server import serve

token = secrets.token_hex(16)
def context():
    key = ec.generate_private_key(ec.SECP256R1())
    subject = x509.Name([x509.NameAttribute(x509.NameOID.COMMON_NAME, "localhost")])
    now = datetime.datetime.now(datetime.timezone.utc)
    cert = (x509.CertificateBuilder().subject_name(subject).issuer_name(subject)
            .public_key(key.public_key()).serial_number(x509.random_serial_number())
            .not_valid_before(now-datetime.timedelta(minutes=10))
            .not_valid_after(now+datetime.timedelta(hours=8)).sign(key, hashes.SHA256()))
    pem = serialization.Encoding.PEM
    ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    with tempfile.TemporaryDirectory() as tmp:
        path = Path(tmp)/"test.pem"
        path.write_bytes(cert.public_bytes(pem)+key.private_bytes(
            pem, serialization.PrivateFormat.PKCS8, serialization.NoEncryption()))
        ctx.load_cert_chain(path)
    print(cert.fingerprint(hashes.SHA256()).hex(), flush=True)
    print(token, flush=True)
    return ctx

def auth(connection, request):
    if request.path != "/deck" or request.headers.get("Authorization") != "Bearer "+token:
        return connection.respond(401, "Unauthorized")

async def connection(ws):
    state = dict(v=1,type="state",volume=41,micMuted=False,playing=False,focus=False,
                 usage=[dict(name="Test PC",limits=[
                     dict(period="5H",remaining=0,resetAt=int(time.time())+3600),
                     dict(period="W",remaining=83,resetAt=int(time.time())+400000),
                     dict(period="M",remaining=None,resetAt=None)])])
    async for text in ws:
        print(text if len(text)<500 else text[:110], flush=True)
        m=json.loads(text)
        if m["type"]=="action":
            a,v=m["action"],m["value"]
            if a=="volume": state["volume"]=int(v)
            if a=="mic": state["micMuted"]=not state["micMuted"]
            if a=="focus": state["focus"]=not state["focus"]
            if a=="transport" and v=="toggle": state["playing"]=not state["playing"]
            await ws.send(json.dumps(dict(v=1,type="ack",id=m["id"],ok=True)))
        if m["type"]=="layout":
            if os.environ.pop("DECK_TEST_LAYOUT",None):
                m["type"]="layout.offer"
                m["tiles"][0]["name"]="Test Key"
                await ws.send(json.dumps(m))
            continue
        await ws.send(json.dumps(state))

async def main():
    async with serve(connection,"127.0.0.1",8765,ssl=context(),process_request=auth):
        await asyncio.Future()

if __name__=="__main__":
    asyncio.run(main())
