"""
Эталонная реализация протокола NEXORA на Python + генерация тестовых векторов.
Проверяет, что C# (Nexora.Security / Nexora.Transport) и Dart (mobile) считают одно и то же.
Запуск: python tools/gen_interop_vectors.py  (нужен пакет cryptography)
"""
import base64, hashlib, json, struct
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import ec
from cryptography.hazmat.primitives.ciphers.aead import AESGCM
from cryptography.hazmat.primitives.kdf.hkdf import HKDF

ORDER = 0xFFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551

def key(label):
    d = int.from_bytes(hashlib.sha256(label).digest(), "big") % (ORDER - 1) + 1
    return ec.derive_private_key(d, ec.SECP256R1())

def spki(priv):
    return priv.public_key().public_bytes(serialization.Encoding.DER, serialization.PublicFormat.SubjectPublicKeyInfo)

def pkcs8(priv):
    return priv.private_bytes(serialization.Encoding.DER, serialization.PrivateFormat.PKCS8, serialization.NoEncryption())

def canon(a, b):
    return a + b if a <= b else b + a

def sas(a, b):
    h = hashlib.sha256(b"nexora-v1-sas" + canon(a, b)).digest()
    n = struct.unpack(">I", h[:4])[0] % 1000000
    s = f"{n:06d}"
    return f"{s[:3]} {s[3:]}"

def hello(nonce, pub, name):
    nb = name.encode()
    return b"NX\x01" + nonce + struct.pack(">H", len(pub)) + pub + bytes([len(nb)]) + nb

def session_keys(priv, peer_pub_spki, init_nonce, resp_nonce):
    peer = serialization.load_der_public_key(peer_pub_spki)
    secret = priv.exchange(ec.ECDH(), peer)
    pub_salt = hashlib.sha256(canon(spki(priv), peer_pub_spki)).digest()
    salt = hashlib.sha256(pub_salt + init_nonce + resp_nonce).digest()
    okm = HKDF(algorithm=hashes.SHA256(), length=64, salt=salt, info=b"nexora-v1-session").derive(secret)
    return okm[:32], okm[32:]

def frame(key, direction, counter, plain):
    c8 = struct.pack(">Q", counter)
    nonce = bytes([direction, 0, 0, 0]) + c8
    aad = bytes([direction]) + c8
    return c8 + AESGCM(key).encrypt(nonce, plain, aad)

A = key(b"nexora-test-initiator")   # телефон
B = key(b"nexora-test-responder")   # ПК
init_nonce = hashlib.sha256(b"nonce-init").digest()
resp_nonce = hashlib.sha256(b"nonce-resp").digest()
a2b, b2a = session_keys(A, spki(B), init_nonce, resp_nonce)
a2b_check, b2a_check = session_keys(B, spki(A), init_nonce, resp_nonce)
assert (a2b, b2a) == (a2b_check, b2a_check), "ключи с двух сторон должны совпасть"

plain_a = b'{"v":1,"type":"ActionRun","id":"00000000-0000-4000-8000-000000000001","ts":1,"payload":{"actionId":"x"}}'
plain_b = b'{"v":1,"type":"MediaState","id":"00000000-0000-4000-8000-000000000002","ts":2,"payload":{"title":"\xd0\x9f\xd1\x80\xd0\xb8\xd0\xb2\xd0\xb5\xd1\x82"}}'

nums = A.private_numbers()
numsB = B.private_numbers()
def b32(i): return i.to_bytes(32, "big")

v = {
  "pkcs8A": pkcs8(A).hex(), "spkiA": spki(A).hex(),
  "pkcs8B": pkcs8(B).hex(), "spkiB": spki(B).hex(),
  "dA": base64.b64encode(b32(nums.private_value)).decode(),
  "xA": base64.b64encode(b32(nums.public_numbers.x)).decode(),
  "yA": base64.b64encode(b32(nums.public_numbers.y)).decode(),
  "dB": base64.b64encode(b32(numsB.private_value)).decode(),
  "xB": base64.b64encode(b32(numsB.public_numbers.x)).decode(),
  "yB": base64.b64encode(b32(numsB.public_numbers.y)).decode(),
  "initNonce": init_nonce.hex(), "respNonce": resp_nonce.hex(),
  "sas": sas(spki(A), spki(B)),
  "helloA": hello(init_nonce, spki(A), "Phone").hex(),
  "plainA": plain_a.hex(), "frameA0": frame(a2b, 1, 0, plain_a).hex(),
  "plainB": plain_b.hex(), "frameB5": frame(b2a, 2, 5, plain_b).hex(),
}
print(json.dumps(v, indent=1))
