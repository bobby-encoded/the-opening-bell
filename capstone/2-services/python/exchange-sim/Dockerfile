# One image per service. Each service is built, tested, shipped and restarted without the others,
# which is the whole reason it is a service.
FROM python:3.15-slim
COPY --from=ghcr.io/astral-sh/uv:0.13.13 /uv /usr/local/bin/uv
WORKDIR /service

# Dependencies first, code second: Docker reuses the dependency layer until pyproject.toml changes,
# so most rebuilds take a second or two.
COPY pyproject.toml .
RUN uv pip install --system --no-cache -r pyproject.toml
COPY app app

# Never run a service as root inside its container.
USER 1000
EXPOSE 8000
CMD ["uvicorn", "app.main:app", "--host", "0.0.0.0", "--port", "8000"]
