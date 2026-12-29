# ADR 0023 - Photos of returned and damaged goods, and the till ticket

- **Status:** accepted
- **Date:** 2026-12-25

## Context
The owner wants a photo of every article that a client brings back or that is damaged, taken with a phone: a button shows a QR code, the phone joins a Wi-Fi made by the PC and sends the photo from a web page. The owner also wants the ticket to look like the ones real shops print.

## Decision: photos
- **Compulsory, checked by the service.** A client return needs at least one photo of each article; a stock correction needs one when goods are missing for the reason Casse, Abîmé or Périmé. The setting "Photo obligatoire pour les retours et les articles abîmés" (tab Stocks, on at first) can lift this.
- **Sent first, joined after.** One message cannot hold many pictures (limit 1 MB), so each photo is sent alone and waits. Recording the return names the photos and joins them in the same transaction. Photos that nothing used are cleared after two days.
- **Proof.** Once joined, neither the row nor the picture can be changed or removed (triggers). At most six photos for each article.
- **Inside the encrypted database** (migration 012), so they are in every backup. Pictures stand in a table of their own and are read only when somebody looks at them.
- **Made small on arrival:** 1280 pixels, about 100 to 400 KB, drawn again as JPEG, which also drops the place and the phone model that phones write in a photo.

## Decision: the phone
**Changed 2026-12-29, at the request of the owner: one scan instead of two.** The window shows a code at once. It opens the page on the shop's own network, by cable or Wi-Fi, which the phone must be on. The small Wi-Fi with two codes below is now the second choice, for a PC on no network or a phone that is not on the shop's Wi-Fi. The price: the photo travels unencrypted on the shop's network, as said below.

- **The PC makes its own small network** with Wi-Fi Direct, which gives an ordinary network name and password. It needs no internet and no administrator and does not disturb the Wi-Fi the PC uses. The older "hosted network" of Windows is missing on many recent Wi-Fi cards.
- **Two codes, one after the other:** join the Wi-Fi, then open the page. One code cannot do both on every phone. The second one appears by itself when the phone has joined.
- **Without Wi-Fi Direct,** the same page is offered on the network the PC is already on.
- **Open only while the window is open.** Network name, password and page address are new each time. The program answers on that one address only, knows two requests (the page, one photo of one article) and refuses everything else. The phone never talks to the service or the database.
- **The page is plain HTTP.** On the PC's own network the Wi-Fi password protects it; on the shop's network somebody on that network could look at a photo on its way. The camera is opened by an ordinary file field, which needs no HTTPS.
- **Firewall:** the installer adds one rule for this program and devices of the same network. If it is missing, the window says so and offers to add it; Windows then asks for an administrator.
- **Phone only.** Choosing a picture file on the PC was removed at the request of the owner.
- **Added packages:** QRCoder 1.6.0 (MIT) draws the codes; Microsoft.Windows.SDK.Contracts only describes the Wi-Fi functions of Windows 10 and 11 to the compiler.

## Decision: the ticket
- The order of shop receipts: shop and tax numbers, number and date, articles on two lines (name, then quantity x price and amount), total in large letters, cash received and change, a closing word, the number as a barcode (Code 128). Only black, for thermal paper.
- Three new settings: RC and NIF, the barcode, the words at the bottom.
- A ticket printed again from the sales history says "DUPLICATA". The cash received is not stored, so the copy shows only what was paid.

## Consequences
- A return cannot be recorded without a phone unless the owner turns the rule off.
- Photos make the database and its backups larger: about 300 KB for each photo.
- The legal content of a ticket in Algeria was not found in a source I could check; it is a question for the accountant.
