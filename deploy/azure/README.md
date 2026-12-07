# Hosting FreakFixer on Azure

`deploy.ps1` puts the whole app on Azure:

| Piece | Azure service | Cost |
|---|---|---|
| Website (`FreakFixer.Web`) | Container App with a public `https://…azurecontainerapps.io` address | Free allowance covers a small site |
| API (`FreakFixer.Api`) | Container App with its own public address (see below) | Free allowance |
| Database | Azure SQL Database, free offer (pauses when idle) | Free |
| Images | Azure Container Registry, Basic | About $5/month |
| Logs | Log Analytics workspace | Free up to 5 GB/month |

On an Azure for Students subscription ($100 credit) that is roughly $5–6 a month.

Both apps scale to zero when nobody is using them. The first visit after a quiet spell
can take up to a minute while the app starts and the database resumes.

### Why the API has a public address

New Container Apps environments are "express" environments, and in those the website
can't reach an internal-only app: the `.internal` address has no matching HTTPS
certificate and plain HTTP between apps isn't allowed. So the API is public, like the
website. That is safe because every API call except the public service catalog needs a
sign-in token, and only the website can create those (they are signed with `JWT_KEY`).
Without one the API answers `401 Unauthorized`.

## First deployment

You need the [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli-windows) and Docker Desktop (running).

```powershell
az login
./deploy/azure/deploy.ps1
```

The script reads the same `.env` file as `docker compose` (`JWT_KEY`, `ADMIN_EMAIL`,
`ADMIN_PASSWORD`, and the optional Google/Facebook keys). On its first run it appends
`AZURE_SUFFIX` and `AZURE_SQL_PASSWORD` to `.env`. Keep them: they name the Azure
resources and unlock the database. It prints the website address at the end.

The default region is `francecentral` (Paris). On Azure for Students, Azure SQL could only be
created in France Central and Belgium Central: Canada Central, North Central US and West US 2
refuse new SQL servers ("Provisioning is restricted in this region"). The website and the
database are kept in the same region on purpose, because every page makes several database
queries. To move closer to Montréal later, open an Azure support request ("Service and
subscription limits") asking for SQL Database in `canadacentral`, then deploy with
`-Location canadacentral`. A resource group can't move regions, so a move means a new
deployment and copying the data over.

## Updating the site

Run `./deploy/azure/deploy.ps1` again. It builds new images, pushes them and rolls both
apps over. Database migrations run when the apps start, as they do locally.

## Google and Facebook sign-in

Put the keys in `.env` and run the script again. Add these redirect URLs in the
Google Cloud console and the Facebook developer dashboard (use the address the script printed):

- `https://<website address>/signin-google`
- `https://<website address>/signin-facebook`

## Useful commands

```powershell
# Live logs from the website or the API
az containerapp logs show -g freakfixer-rg -n freakfixer-web --follow
az containerapp logs show -g freakfixer-rg -n freakfixer-api --follow

# The website address
az containerapp show -g freakfixer-rg -n freakfixer-web --query properties.configuration.ingress.fqdn -o tsv
```

## Removing everything

This deletes the apps, the registry **and the database with all its data**:

```powershell
az group delete -n freakfixer-rg
```
