# Putting the server online

**Test it on this PC first** (Docker Desktop running; about one minute once the images are built):

    cloud/api/.venv/Scripts/python deploy/test_docker.py

**On a real server** (Linux with Docker; the domain name must already point to it; ports 80 and 443 open):

1. `python3 deploy/make_secrets.py shop.example.com` writes `deploy/server.env` and `deploy/api.env`. Keep a copy of both somewhere else.
2. Start, and use the same line again after each new version:

       docker compose --env-file deploy/server.env -f docker-compose.yml -f deploy/docker-compose.production.yml up -d --build

3. Create the first admin once, with the `ADMIN_BOOTSTRAP_TOKEN` of `deploy/api.env`:

       curl -X POST https://shop.example.com/api/v1/auth/admin/bootstrap -H "X-Bootstrap-Token: ..." \
            -H "Content-Type: application/json" -d '{"email":"...","password":"...","name":"..."}'

4. Copy the volumes `facturation_dumps` and `facturation_cloud_backups` to another place regularly. A copy on the same server is lost with it.

`docker compose down` keeps the data; adding `--volumes` deletes it.
