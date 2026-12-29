# Putting the server online

**Test it on this PC first** (Docker Desktop running; about one minute once the images are built):

    cloud/api/.venv/Scripts/python deploy/test_docker.py

**On a real server** (Linux with Docker; the domain name must already point to it; ports 80 and 443 open):

1. `python3 deploy/make_secrets.py shop.example.com` writes `deploy/server.env` and `deploy/api.env`. Keep a copy of both somewhere else.
2. Start, and use the same line again after each new version:

       docker compose --env-file deploy/server.env -f docker-compose.yml -f deploy/docker-compose.production.yml up -d --build

3. Open `https://shop.example.com`. A new server asks for the first account: type the `ADMIN_BOOTSTRAP_TOKEN` of `deploy/api.env` as
   "Code d'installation". Then switch on the second factor in "Mon compte". Other people are added in "Équipe".
4. To demand the second factor from everybody, add `REQUIRE_ADMIN_2FA=true` to `deploy/api.env` and start again. Without it a person only reaches "Mon compte".
5. Add the lines below that you want to `deploy/api.env` and start again. On the home page of the panel, "Envoyer un essai" tells whether alerts arrive.

**Alerts on your telephone (Telegram).** In Telegram, write `/newbot` to `@BotFather`; it gives a token. Write any word to your new bot, then open
`https://api.telegram.org/bot<token>/getUpdates` and read the number after `"chat":{"id":`. Every morning at 8 h the bot sends one message, even when
all is well: a morning without a message means the server is in trouble.

    TELEGRAM_BOT_TOKEN=123456:abc
    TELEGRAM_CHAT_ID=987654321

**E-mail** (keys and reminders to the shops, 30, 7 and 1 days before the end; `REMIND_CUSTOMERS=false` stops the reminders). With Gmail the password is an
"app password", not the one of the account:

    SMTP_HOST=smtp.gmail.com
    SMTP_USER=me@gmail.com
    SMTP_PASSWORD=...
    ALERT_EMAILS=me@gmail.com

**Your name on the payment receipts:**

    VENDOR_NAME=Facturation & Caisse
    VENDOR_DETAILS=Alger, 0550 00 00 00

## Copies

The database is copied once a day, and the shops send their backups. Every 6 hours the server copies both once more into the volume `facturation_copies`,
where a file stays 30 days after the original is gone. To put this second copy on another disk, add `COPIES_PATH=/mnt/disk2/copies` to `deploy/server.env`
and give the folder to the program: `chown 10001 /mnt/disk2/copies`.

**All of this is lost with the server** (fire, closed account). Now and then copy the folder `copies` to your own PC.

To put a copy of the database back into a new, empty server (step 2 done, nobody signed in yet), with `deploy/api.env` of the old server:

    docker compose ... stop api worker beat
    docker compose ... exec db psql -U facturation -d postgres -c "DROP DATABASE facturation" -c "CREATE DATABASE facturation"
    gunzip -c facturation-<date>.sql.gz | docker compose ... exec -T db psql -q -U facturation -d facturation
    docker compose ... start api worker beat

The backups of the shops go back into the volume `facturation_cloud_backups` (the content of `copies/shops`).

`docker compose down` keeps the data; adding `--volumes` deletes it.
