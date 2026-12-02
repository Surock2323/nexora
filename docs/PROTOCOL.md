# Протокол NEXORA (v1)

Транспорты: TCP (порт 48620, кадр = длина[4, BE] + данные), BLE GATT (служба `a7c10001-4e58-4f52-8a00-6e65786f7261`,
RX `…0002` — запись с телефона, TX `…0003` — уведомления с ПК; кадр режется на пакеты `[1][длина:4][данные]`, `[0][данные]`).
Обнаружение: UDP-рассылка `NEXORA_DISCOVER` на порт 48621 → ответ `{"app":"nexora","name":…,"port":48620}`.

Рукопожатие (открытый текст): `Hello = 4E 58 01 | nonce(32) | длина ключа(2) | SPKI-ключ P-256 | длина имени(1) | имя UTF-8`.
Инициатор (телефон) шлёт первым, ПК отвечает своим.
Ключ сессии: ECDH P-256 → HKDF-SHA256(salt = SHA256( SHA256(отсортированные ключи) || nonceИнициатора || nonceОтветчика ),
info = "nexora-v1-session") → 64 байта: первые 32 — инициатор→ответчик, вторые 32 — ответчик→инициатор.
Шифрование кадров: AES-256-GCM, кадр = counter(8, BE) | шифртекст | тег(16); nonce = [направление 1|2][0,0,0][counter],
AAD = [направление][counter]. Счётчик строго возрастает — повторы отклоняются.
Код сверки: SHA256("nexora-v1-sas" || отсортированные ключи) → первые 4 байта mod 1 000 000 → «123 456».
Затем обе стороны шлют зашифрованный `PairConfirm {accept}`; сессия открывается, только если оба согласны.

Сообщения (JSON `{v,type,id,ts,payload}`):
- Телефон → ПК: `Hello{battery}`, `TouchMove{dx,dy}`, `TouchClick{button,count}`, `TouchScroll{amount}`,
  `TouchDrag{state:start|end}`, `KeyEvent{key|keys}`, `TextInput{text}`, `MediaCommand{cmd:playpause|next|prev|volume|mute|brightness,level}`,
  `ActionRun{actionId}` (только id сохранённых действий), `AiRequest{text}` (создаёт черновик на ПК),
  `VoiceCommand{text}` (короткая голосовая команда: громкость, пауза, «открой …»; опасные команды невозможны).
- ПК → телефон: `PanelSync{panels}`, `MediaState`, `SystemStats`, `Notification{category,priority,title,body,ts}`,
  `ActionResult{actionId,success,message}`, `AiResult{ok,message}`, `PanelSwitch{panelId}` (автопереключение панели), `VoiceResult{ok,message}`.
`MediaState` содержит `brightness` (null — недоступна), `SystemStats` — `temp` (°C по ACPI или null).
Ограничения на ПК: ввод — до 150 событий/с, команды — до 8/с на сессию; при систематическом превышении сессия закрывается.
