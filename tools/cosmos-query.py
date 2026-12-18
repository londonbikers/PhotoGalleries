#!/usr/bin/env python3
"""Run a read-only SQL query against one of the photos site's Cosmos DB databases.

Uses the account's read-only key, fetched with the Azure CLI at run time and never printed,
so the query cannot change any data. Sign in first with `az login` (see README).

Examples:
  tools/cosmos-query.py prod "SELECT VALUE COUNT(1) FROM c WHERE c.Active = true"
  tools/cosmos-query.py test "SELECT TOP 5 c.id, c.Name, c.Created FROM c ORDER BY c.Created DESC"
  tools/cosmos-query.py dev --container Images "SELECT TOP 3 i.id, i.Views FROM i ORDER BY i.Views DESC"
"""
import argparse
import json
import subprocess
import sys

ACCOUNT = "lb-photogalleries-dev"  # holds all three databases, despite the name
RESOURCE_GROUP = "rg-londonbikers-photos-data"
SUBSCRIPTION = "sub-londonbikers-photos"
DATABASES = {"dev": "PhotoGalleries", "test": "PhotoGalleriesTest", "prod": "PhotoGalleriesProd"}


def read_only_key() -> str:
    result = subprocess.run(
        ["az", "cosmosdb", "keys", "list", "--type", "read-only-keys",
         "-n", ACCOUNT, "-g", RESOURCE_GROUP, "--subscription", SUBSCRIPTION,
         "--query", "primaryReadonlyMasterKey", "-o", "tsv"],
        capture_output=True, text=True)
    if result.returncode != 0:
        sys.exit("Couldn't get the read-only key. Are you signed in? Run `az login` (see README).\n" + result.stderr)
    return result.stdout.strip()


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("env", choices=DATABASES.keys())
    parser.add_argument("sql")
    parser.add_argument("--container", default="Galleries",
                        help="Galleries (default), Images, Categories, Users, ...")
    args = parser.parse_args()

    try:
        from azure.cosmos import CosmosClient
    except ImportError:
        sys.exit("azure-cosmos isn't installed. Run this with ~/.venvs/cosmos/bin/python, "
                 "or: python3 -m venv ~/.venvs/cosmos && ~/.venvs/cosmos/bin/pip install azure-cosmos")

    client = CosmosClient(f"https://{ACCOUNT}.documents.azure.com:443/", read_only_key())
    container = client.get_database_client(DATABASES[args.env]).get_container_client(args.container)
    items = container.query_items(args.sql, enable_cross_partition_query=True)
    json.dump(list(items), sys.stdout, indent=2, default=str)
    print()


if __name__ == "__main__":
    main()
