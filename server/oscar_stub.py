"""Minimal OSCAR (FLAP/SNAC) dummy server for ICQ 2000a local login testing."""

from __future__ import annotations

import argparse
import dataclasses
import logging
import socket
import struct
import threading
import time
from typing import Dict, List, Optional, Tuple

FLAP_MARKER = 0x2A
FLAP_CH_SIGNON = 1
FLAP_CH_SNAC = 2
FLAP_CH_ERROR = 3
FLAP_CH_CLOSE = 4
FLAP_CH_KEEPALIVE = 5

SUPPORTED_FAMILIES = [
    0x0001,
    0x0002,
    0x0003,
    0x0004,
    0x0006,
    0x0008,
    0x0009,
    0x000A,
    0x000B,
    0x000C,
    0x0013,
    0x0015,
]

logging.basicConfig(
    level=logging.INFO,
    format="%(asctime)s [%(levelname)s] %(message)s",
)
log = logging.getLogger("oscar_stub")


def tlv(tlv_type: int, value: bytes) -> bytes:
    """Encode a single big-endian OSCAR TLV."""
    return struct.pack(">HH", tlv_type, len(value)) + value


def parse_tlvs(data: bytes) -> Dict[int, bytes]:
    """Parse sequential big-endian TLVs into a dict (last wins on duplicate)."""
    out: Dict[int, bytes] = {}
    pos = 0
    while pos + 4 <= len(data):
        t, length = struct.unpack(">HH", data[pos : pos + 4])
        pos += 4
        val = data[pos : pos + length]
        pos += length
        out[t] = val
    return out


def encode_snac(
    family: int, subtype: int, body: bytes = b"", flags: int = 0, req_id: int = 0
) -> bytes:
    """Encode a SNAC header and body."""
    return struct.pack(">HHH I".replace(" ", ""), family, subtype, flags, req_id) + body


def parse_snac(data: bytes) -> Tuple[int, int, int, int, bytes]:
    """Decode SNAC header and return (family, subtype, flags, req_id, body)."""
    family, subtype, flags, req_id = struct.unpack(">HHHI", data[:10])
    body = data[10:]
    if flags & 0x8000 and len(body) >= 2:
        l_len = struct.unpack(">H", body[:2])[0]
        body = body[2 + l_len :]
    return family, subtype, flags, req_id, body


def recv_exact(sock: socket.socket, n: int) -> Optional[bytes]:
    """Read exactly n bytes from socket or return None on EOF."""
    buf = bytearray()
    while len(buf) < n:
        chunk = sock.recv(n - len(buf))
        if not chunk:
            return None
        buf.extend(chunk)
    return bytes(buf)


def recv_flap(sock: socket.socket) -> Optional[Tuple[int, int, bytes]]:
    """Read a single FLAP frame and return (channel, seq, payload)."""
    hdr = recv_exact(sock, 6)
    if hdr is None:
        return None
    marker, channel, seq, length = struct.unpack(">BBHH", hdr)
    if marker != FLAP_MARKER:
        raise ValueError(f"Invalid FLAP marker: 0x{marker:02X} (hdr={hdr.hex()})")
    payload = recv_exact(sock, length) if length else b""
    if payload is None:
        return None
    return channel, seq, payload


@dataclasses.dataclass
class FlapSender:
    """Thread-safe FLAP frame sender with auto-incrementing sequence numbers."""

    sock: socket.socket
    seq: int = 0
    lock: threading.Lock = dataclasses.field(default_factory=threading.Lock)

    def send_flap(self, channel: int, payload: bytes) -> None:
        with self.lock:
            self.seq = (self.seq + 1) & 0xFFFF
            frame = struct.pack(">BBHH", FLAP_MARKER, channel, self.seq, len(payload)) + payload
            self.sock.sendall(frame)

    def send_snac(
        self, family: int, subtype: int, body: bytes = b"", flags: int = 0, req_id: int = 0
    ) -> None:
        log.info(
            "  -> SNAC(0x%04X, 0x%04X) req=0x%08X len=%d",
            family,
            subtype,
            req_id,
            len(body),
        )
        self.send_flap(FLAP_CH_SNAC, encode_snac(family, subtype, body, flags, req_id))


class StubState:
    """Shared in-memory session mapping for cookies -> UIN."""

    def __init__(self, bos_host: str, bos_port: int) -> None:
        self.bos_host = bos_host
        self.bos_port = bos_port
        self.cookies: Dict[bytes, str] = {}
        self.next_uin = 100001
        self.lock = threading.Lock()

    def issue_cookie(self, uin: str) -> bytes:
        cookie = f"TGICQ-STUB-{uin}-{int(time.time())}".encode("ascii").ljust(64, b"\x00")
        with self.lock:
            self.cookies[cookie] = uin
        return cookie

    def resolve_cookie(self, cookie: bytes) -> str:
        with self.lock:
            return self.cookies.get(cookie, "100001")


def build_rate_limits_body(families: List[int]) -> bytes:
    """Build a permissive SNAC(0x01, 0x07) rate limit response with 1 class."""
    # Rate class 1: window=80, clear=2500, alert=2000, limit=1500, disconnect=800,
    # current=6000, max=6000, last_time=0, cur_state=0
    class_def = struct.pack(">HIIIIIIIIB", 1, 80, 2500, 2000, 1500, 800, 6000, 6000, 0, 0)
    pairs = []
    for fam in families:
        for sub in range(1, 0x20):
            pairs.append((fam, sub))
    pair_bytes = b"".join(struct.pack(">HH", f, s) for f, s in pairs)
    group_def = struct.pack(">HH", 1, len(pairs)) + pair_bytes
    return struct.pack(">H", 1) + class_def + group_def


def lnts(text: str) -> bytes:
    """Encode a length-prefixed null-terminated string (little-endian)."""
    raw = text.encode("ascii", "replace") + b"\x00"
    return struct.pack("<H", len(raw)) + raw


def pack_icq_chunk(my_uin: int, data_type: int, icq_seq: int, payload: bytes = b"") -> bytes:
    """Pack an ICQ Family 0x15 TLV(0x0001) chunk with exact little-endian length."""
    inner = struct.pack("<IHH", my_uin, data_type, icq_seq) + payload
    return struct.pack("<H", len(inner)) + inner


def build_full_info_replies(my_uin: int, target_uin: int, icq_seq: int) -> List[bytes]:
    """Build the 8 ordered SNAC(0x15, 0x03) 0x07DA replies expected for 0x04D0."""
    nick = f"User{target_uin}"
    ok = b"\x0a"
    # 0: 0x00C8 Basic Info
    basic = (
        struct.pack("<H", 0x00C8)
        + ok
        + lnts(nick)
        + lnts("Dummy")
        + lnts("User")
        + lnts(f"{target_uin}@localhost")
        + lnts("")  # HomeCity
        + lnts("")  # HomeState
        + lnts("")  # HomePhone
        + lnts("")  # HomeFax
        + lnts("")  # HomeAddress
        + lnts("")  # HomeCell
        + lnts("")  # HomeZipCode
        + struct.pack("<HBBBBBB", 0, 0, 1, 0, 0, 0, 0)
    )
    # 1: 0x00DC More Info
    more = (
        struct.pack("<H", 0x00DC)
        + ok
        + struct.pack("<HB", 25, 0)
        + lnts("")  # HomeHomepage
        + struct.pack("<HBBBBB", 2000, 1, 1, 0, 0, 0)
    )
    # 2: 0x00EB Extended Email Info
    ext_email = struct.pack("<H", 0x00EB) + ok + b"\x00"
    # 3: 0x010E Homepage Category
    hp_cat = struct.pack("<H", 0x010E) + ok + b"\x00"
    # 4: 0x00D2 Work Info
    work = (
        struct.pack("<H", 0x00D2)
        + ok
        + lnts("")  # WorkCity
        + lnts("")  # WorkState
        + lnts("")  # WorkPhone
        + lnts("")  # WorkFax
        + lnts("")  # WorkAddress
        + lnts("")  # WorkZipCode
        + struct.pack("<H", 0)
        + lnts("")  # WorkCompany
        + lnts("")  # WorkDepartment
        + lnts("")  # WorkJobTitle
        + struct.pack("<H", 0)
        + lnts("")  # WorkHomepage
    )
    # 5: 0x00E6 About Info
    about = struct.pack("<H", 0x00E6) + ok + lnts("Connected to TG-ICQ dummy stub server")
    # 6: 0x00F0 Interests
    interests = struct.pack("<H", 0x00F0) + ok + b"\x00"
    # 7: 0x00FA Affiliations (Past & Groups)
    affil = struct.pack("<H", 0x00FA) + ok + b"\x00\x00"

    return [
        pack_icq_chunk(my_uin, 0x07DA, icq_seq, body)
        for body in (basic, more, ext_email, hp_cat, work, about, interests, affil)
    ]


def build_self_info(uin: str) -> bytes:
    """Build SNAC(0x01, 0x0F) online user info."""
    uin_b = uin.encode("ascii")
    now = int(time.time())
    tlvs = (
        tlv(0x0001, struct.pack(">H", 0x0010))  # User class: ICQ
        + tlv(0x0006, struct.pack(">I", 0x00000000))  # Status: Online
        + tlv(0x000A, socket.inet_aton("127.0.0.1"))  # External IP
        + tlv(0x000F, struct.pack(">I", 0))  # Idle time
        + tlv(0x0003, struct.pack(">I", now))  # Signon time
        + tlv(0x0005, struct.pack(">I", now - 86400))  # Member since
        + tlv(0x001E, struct.pack(">I", 0))  # Unknown / ICQ status flags
    )
    return struct.pack(">B", len(uin_b)) + uin_b + struct.pack(">HH", 0, 7) + tlvs


def handle_bos_session(
    sock: socket.socket,
    sender: FlapSender,
    state: StubState,
    initial_cookie: Optional[bytes] = None,
) -> None:
    """Handle OSCAR BOS connection lifecycle."""
    uin = "100001"
    if initial_cookie is not None:
        uin = state.resolve_cookie(initial_cookie)
        log.info("[BOS] Handed off UIN=%s", uin)
    else:
        sender.send_flap(FLAP_CH_SIGNON, struct.pack(">I", 1))
        frame = recv_flap(sock)
        if frame is None:
            return
        ch, _, payload = frame
        log.info("[BOS] <- FLAP ch=%d len=%d hex=%s", ch, len(payload), payload[:64].hex())
        if ch != FLAP_CH_SIGNON or len(payload) < 4:
            return
        tlvs = parse_tlvs(payload[4:])
        cookie = tlvs.get(0x0006, b"")
        uin = state.resolve_cookie(cookie)
        log.info("[BOS] Authenticated cookie for UIN=%s", uin)

    # Advertise supported SNAC families
    fam_bytes = b"".join(struct.pack(">H", f) for f in SUPPORTED_FAMILIES)
    sender.send_snac(0x0001, 0x0003, fam_bytes)

    client_families: List[int] = list(SUPPORTED_FAMILIES)

    while True:
        frame = recv_flap(sock)
        if frame is None:
            log.info("[BOS] Client disconnected (UIN=%s)", uin)
            break
        ch, seq, payload = frame
        if ch == FLAP_CH_KEEPALIVE:
            log.debug("[BOS] <- Keepalive seq=%d", seq)
            continue
        if ch == FLAP_CH_CLOSE:
            log.info("[BOS] <- FLAP Close seq=%d", seq)
            break
        if ch != FLAP_CH_SNAC or len(payload) < 10:
            log.info("[BOS] <- FLAP ch=%d len=%d hex=%s", ch, len(payload), payload.hex())
            continue

        family, subtype, flags, req_id, body = parse_snac(payload)
        log.info(
            "[BOS] <- SNAC(0x%04X, 0x%04X) flags=0x%04X req=0x%08X len=%d body=%s",
            family,
            subtype,
            flags,
            req_id,
            len(body),
            body[:48].hex(),
        )

        if family == 0x0001:
            if subtype == 0x0017:  # Client versions
                # Parse pairs of (family, version)
                client_families = []
                resp = bytearray()
                for i in range(0, len(body) - (len(body) % 4), 4):
                    f, v = struct.unpack(">HH", body[i : i + 4])
                    client_families.append(f)
                    resp.extend(struct.pack(">HH", f, v))
                if not resp:
                    resp.extend(b"".join(struct.pack(">HH", f, 1) for f in SUPPORTED_FAMILIES))
                sender.send_snac(0x0001, 0x0018, bytes(resp), req_id=req_id)
                sender.send_snac(0x0001, 0x0013, struct.pack(">H", 4) + tlv(0x000B, struct.pack(">H", 0)))
            elif subtype == 0x0006:  # Rate limits request
                fams = client_families or SUPPORTED_FAMILIES
                sender.send_snac(0x0001, 0x0007, build_rate_limits_body(fams), req_id=req_id)
            elif subtype == 0x0008:  # Rate limits ack
                pass
            elif subtype == 0x000E:  # Self info request
                sender.send_snac(0x0001, 0x000F, build_self_info(uin), req_id=req_id)
            elif subtype == 0x0002:  # Client ready
                log.info("[BOS] Client READY! UIN=%s is now ONLINE on dummy server.", uin)
            elif subtype == 0x001E:  # Set status
                log.info("[BOS] Client updated status (UIN=%s)", uin)
            elif subtype == 0x0004:  # Service request
                if len(body) >= 2:
                    req_fam = struct.unpack(">H", body[:2])[0]
                    log.info("[BOS] Service request for family 0x%04X", req_fam)

        elif family == 0x0002 and subtype == 0x0002:  # Location rights
            sender.send_snac(
                0x0002,
                0x0003,
                tlv(0x0001, struct.pack(">H", 512)) + tlv(0x0002, struct.pack(">H", 512)),
                req_id=req_id,
            )
        elif family == 0x0003 and subtype == 0x0002:  # Buddy rights
            sender.send_snac(
                0x0003,
                0x0003,
                tlv(0x0001, struct.pack(">H", 600))
                + tlv(0x0002, struct.pack(">H", 512))
                + tlv(0x0003, struct.pack(">H", 512)),
                req_id=req_id,
            )
        elif family == 0x0004 and subtype == 0x0004:  # ICBM params req
            sender.send_snac(
                0x0004,
                0x0005,
                struct.pack(">HIHHHI", 0, 0x0000000B, 8000, 999, 999, 0),
                req_id=req_id,
            )
        elif family == 0x0009 and subtype == 0x0002:  # Privacy/BOS rights
            sender.send_snac(
                0x0009,
                0x0003,
                tlv(0x0001, struct.pack(">H", 512)) + tlv(0x0002, struct.pack(">H", 512)),
                req_id=req_id,
            )
        elif family == 0x000B and subtype == 0x0002:  # Stats min report interval
            pass
        elif family == 0x0013:  # SSI / Feedbag
            if subtype == 0x0002:  # SSI rights
                max_items = struct.pack(">21H", *([100] * 21))
                sender.send_snac(0x0013, 0x0003, tlv(0x0004, max_items), req_id=req_id)
            elif subtype in (0x0004, 0x0005):  # SSI roster request
                sender.send_snac(
                    0x0013,
                    0x0006,
                    struct.pack(">BHI", 0, 0, int(time.time())),
                    req_id=req_id,
                )
        elif family == 0x0015 and subtype == 0x0002:  # ICQ extensions
            tlvs = parse_tlvs(body)
            icq_data = tlvs.get(0x0001, b"")
            if len(icq_data) >= 10:
                chunk_len, my_uin, data_type, icq_seq = struct.unpack("<HIHH", icq_data[:10])
                log.info(
                    "[BOS] ICQ Meta/Offline req uin=%d type=0x%04X seq=%d data=%s",
                    my_uin,
                    data_type,
                    icq_seq,
                    icq_data[10:].hex(),
                )
                if data_type == 0x003C:  # Request offline messages -> send end-of-offline
                    resp_pkt = pack_icq_chunk(my_uin, 0x0042, icq_seq)
                    sender.send_snac(0x0015, 0x0003, tlv(0x0001, resp_pkt), req_id=req_id)
                elif data_type == 0x07D0:  # Meta info request
                    sub_type = struct.unpack("<H", icq_data[10:12])[0] if len(icq_data) >= 12 else 0
                    if sub_type == 0x04D0:  # Full user info request -> 8 ordered packets
                        target_uin = (
                            struct.unpack("<I", icq_data[12:16])[0]
                            if len(icq_data) >= 16
                            else my_uin
                        )
                        replies = build_full_info_replies(my_uin, target_uin, icq_seq)
                        for idx, pkt in enumerate(replies):
                            snac_flags = 0x0001 if idx < len(replies) - 1 else 0x0000
                            sender.send_snac(
                                0x0015,
                                0x0003,
                                tlv(0x0001, pkt),
                                flags=snac_flags,
                                req_id=req_id,
                            )
                    elif sub_type in (0x04B2, 0x04BA):  # Short user info request
                        target_uin = (
                            struct.unpack("<I", icq_data[12:16])[0]
                            if len(icq_data) >= 16
                            else my_uin
                        )
                        short_body = (
                            struct.pack("<HB", 0x0104, 0x0A)
                            + lnts(f"User{target_uin}")
                            + lnts("Dummy")
                            + lnts("User")
                            + lnts(f"{target_uin}@localhost")
                            + struct.pack("<BBB", 1, 0, 0)
                        )
                        sender.send_snac(
                            0x0015,
                            0x0003,
                            tlv(0x0001, pack_icq_chunk(my_uin, 0x07DA, icq_seq, short_body)),
                            req_id=req_id,
                        )
                    elif sub_type == 0x0898:  # XML key query (e.g. <key>BannersIP</key>)
                        xml_body = struct.pack("<HB", 0x0898, 0x0A) + lnts("<value>127.0.0.1</value>")
                        sender.send_snac(
                            0x0015,
                            0x0003,
                            tlv(0x0001, pack_icq_chunk(my_uin, 0x07DA, icq_seq, xml_body)),
                            req_id=req_id,
                        )
                    else:
                        ack_body = struct.pack("<HB", sub_type, 0x0A)
                        sender.send_snac(
                            0x0015,
                            0x0003,
                            tlv(0x0001, pack_icq_chunk(my_uin, 0x07DA, icq_seq, ack_body)),
                            req_id=req_id,
                        )


def handle_auth_client(sock: socket.socket, addr: Tuple[str, int], state: StubState) -> None:
    """Handle Authorizer connection (port 5190); also supports direct BOS cookie handoff."""
    log.info("[AUTH] Connection from %s:%d", addr[0], addr[1])
    sender = FlapSender(sock)
    try:
        sender.send_flap(FLAP_CH_SIGNON, struct.pack(">I", 1))
        frame = recv_flap(sock)
        if frame is None:
            return
        ch, seq, payload = frame
        log.info("[AUTH] <- FLAP ch=%d seq=%d len=%d hex=%s", ch, seq, len(payload), payload[:80].hex())

        if ch == FLAP_CH_SIGNON and len(payload) > 4:
            # Either BOS cookie, Classic Ch1 roasted-password signon, or BigFlap/BUCP flags (0x8003)
            tlvs = parse_tlvs(payload[4:])
            if 0x0006 in tlvs:
                handle_bos_session(sock, sender, state, initial_cookie=tlvs[0x0006])
                return
            if 0x0001 in tlvs and 0x0002 in tlvs:
                uin = tlvs.get(0x0001, b"100001").decode("ascii", "replace")
                log.info(
                    "[AUTH] Classic Ch1 Signon for UIN=%s -> redirecting to BOS %s:%d",
                    uin,
                    state.bos_host,
                    state.bos_port,
                )
                cookie = state.issue_cookie(uin)
                resp = (
                    tlv(0x0001, uin.encode("ascii"))
                    + tlv(0x0005, f"{state.bos_host}:{state.bos_port}".encode("ascii"))
                    + tlv(0x0006, cookie)
                )
                sender.send_flap(FLAP_CH_CLOSE, resp)
                return

        # BUCP SNAC-based auth (SNAC 0x17)
        while True:
            frame = recv_flap(sock)
            if frame is None:
                break
            ch, seq, payload = frame
            if ch != FLAP_CH_SNAC or len(payload) < 10:
                log.info("[AUTH] <- FLAP ch=%d seq=%d len=%d hex=%s", ch, seq, len(payload), payload.hex())
                if ch == FLAP_CH_CLOSE:
                    break
                continue

            family, subtype, flags, req_id, body = parse_snac(payload)
            log.info(
                "[AUTH] <- SNAC(0x%04X, 0x%04X) req=0x%08X len=%d body=%s",
                family,
                subtype,
                req_id,
                len(body),
                body[:80].hex(),
            )
            if family == 0x0017 and subtype == 0x0006:  # Auth key request
                tlvs = parse_tlvs(body)
                uin = tlvs.get(0x0001, b"100001").decode("ascii", "replace")
                log.info("[AUTH] BUCP key request for UIN=%s", uin)
                key = b"1234567890"
                sender.send_snac(0x0017, 0x0007, struct.pack(">H", len(key)) + key, req_id=req_id)
            elif family == 0x0017 and subtype == 0x0002:  # Login request (MD5)
                tlvs = parse_tlvs(body)
                uin = tlvs.get(0x0001, b"100001").decode("ascii", "replace")
                log.info("[AUTH] BUCP login accepted (dummy auth) for UIN=%s", uin)
                cookie = state.issue_cookie(uin)
                resp = (
                    tlv(0x0001, uin.encode("ascii"))
                    + tlv(0x0005, f"{state.bos_host}:{state.bos_port}".encode("ascii"))
                    + tlv(0x0006, cookie)
                    + tlv(0x0011, b"user@localhost")
                )
                sender.send_snac(0x0017, 0x0003, resp, req_id=req_id)
                sender.send_flap(FLAP_CH_CLOSE, b"")
                break
            elif family == 0x0017 and subtype == 0x0004:  # New UIN registration request
                with state.lock:
                    uin = str(state.next_uin)
                    state.next_uin += 1
                log.info("[AUTH] Dummy new UIN registration -> %s", uin)
                cookie = state.issue_cookie(uin)
                resp = (
                    tlv(0x0001, uin.encode("ascii"))
                    + tlv(0x0005, f"{state.bos_host}:{state.bos_port}".encode("ascii"))
                    + tlv(0x0006, cookie)
                )
                sender.send_snac(0x0017, 0x0005, resp, req_id=req_id)
                sender.send_flap(FLAP_CH_CLOSE, b"")
                break
    except Exception as exc:
        log.exception("[AUTH] Error handling %s: %s", addr, exc)
    finally:
        sock.close()


def handle_bos_client(sock: socket.socket, addr: Tuple[str, int], state: StubState) -> None:
    """Handle direct BOS connection (port 5191)."""
    log.info("[BOS] Connection from %s:%d", addr[0], addr[1])
    sender = FlapSender(sock)
    try:
        handle_bos_session(sock, sender, state)
    except Exception as exc:
        log.exception("[BOS] Error handling %s: %s", addr, exc)
    finally:
        sock.close()


def serve_tcp(host: str, port: int, handler, state: StubState) -> None:
    """Bind and accept TCP connections in daemon threads."""
    srv = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    srv.bind((host, port))
    srv.listen(16)
    log.info("Listening TCP %s:%d", host, port)
    while True:
        conn, addr = srv.accept()
        t = threading.Thread(target=handler, args=(conn, addr, state), daemon=True)
        t.start()


def serve_udp_monitor(host: str, port: int) -> None:
    """Monitor UDP port 4000 in case ICQ 2000a sends legacy UDP packets."""
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.bind((host, port))
    log.info("Monitoring UDP %s:%d", host, port)
    while True:
        data, addr = sock.recvfrom(4096)
        log.info("[UDP:%d] <- from %s:%d len=%d hex=%s", port, addr[0], addr[1], len(data), data[:80].hex())


def main() -> None:
    parser = argparse.ArgumentParser(description="Dummy OSCAR stub server for ICQ 2000a")
    parser.add_argument("--host", default="127.0.0.1", help="Bind host (default: 127.0.0.1)")
    parser.add_argument("--auth-port", type=int, default=5190, help="Authorizer port (default: 5190)")
    parser.add_argument("--bos-port", type=int, default=5191, help="BOS port (default: 5191)")
    parser.add_argument("--udp-port", type=int, default=4000, help="UDP monitor port (default: 4000)")
    args = parser.parse_args()

    state = StubState(bos_host=args.host, bos_port=args.bos_port)
    threading.Thread(target=serve_tcp, args=(args.host, args.auth_port, handle_auth_client, state), daemon=True).start()
    threading.Thread(target=serve_tcp, args=(args.host, args.bos_port, handle_bos_client, state), daemon=True).start()
    threading.Thread(target=serve_udp_monitor, args=(args.host, args.udp_port), daemon=True).start()

    try:
        while True:
            time.sleep(1)
    except KeyboardInterrupt:
        log.info("Shutting down stub server.")


if __name__ == "__main__":
    main()
