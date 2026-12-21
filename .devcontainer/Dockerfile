# Ubuntu 24.04 + .NET 10 SDK. The VPS is on Ubuntu 22.04, with .NET from the ppa:dotnet/backports feed.
FROM mcr.microsoft.com/devcontainers/dotnet:1-10.0-noble

# The base image ships a Yarn apt source whose signing key no longer verifies, so any apt-get update fails,
# including the ones the devcontainer features run at build time. Nothing here uses Yarn, so drop the source
# before the features install.
RUN rm -f /etc/apt/sources.list.d/yarn.list

# postCreateCommand builds a Python venv for tools/cosmos-query.py, and Ubuntu's python3 ships without the venv module.
RUN apt-get update && apt-get install -y --no-install-recommends python3-venv && rm -rf /var/lib/apt/lists/*
