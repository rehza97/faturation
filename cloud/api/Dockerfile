FROM python:3.12-slim
WORKDIR /srv
COPY requirements.txt .
RUN pip install --no-cache-dir -r requirements.txt

# An account without rights for production. The folders belong to it, so new volumes mounted there do too.
RUN useradd --uid 10001 --no-create-home app && mkdir -p /data/releases /backups /copies && chown -R app /data /backups /copies

COPY . .
CMD ["sh","-c","alembic upgrade head && uvicorn app.main:app --host 0.0.0.0 --port 8000 --proxy-headers"]
