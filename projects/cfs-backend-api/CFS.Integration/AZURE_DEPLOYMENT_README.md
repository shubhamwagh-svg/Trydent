# Azure DEV deployment checklist

Existing platform assumptions:
- Resource group: `rg-cfs-dev`
- AKS: `aks-cfs-dev`
- Namespace: `cfs`
- ACR resource: `cfsdevacr`
- ACR login server: `cfsdevacr-atg4f8hgf0apg9e4.azurecr.io`
- APIM: `apim-cfs-dev`
- Internal Envoy gateway already routes private AKS services

Recommended new resources:
- PostgreSQL database: `cfs_integration` on the existing Flexible Server
- Service Bus Standard namespace: `sb-cfs-dev-ci-01`
- Topic: `cfs-business-events`
- Subscription: `integration-webhooks`
- Queues: `gate-commands`, `yard-commands`
- Optional Key Vault for partner secrets

## Deploy Kubernetes manifests

```powershell
kubectl apply -f .\k8s\integration-configmap.yaml
kubectl apply -f .\k8s\integration-service.yaml
kubectl apply -f .\k8s\integration-deployment.yaml
kubectl apply -f .\k8s\integration-worker-deployment.yaml
kubectl apply -f .\k8s\integration-http-route.yaml

kubectl rollout status deployment/cfs-integration -n cfs
kubectl get pods -n cfs -l app=cfs-integration
```

## APIM

Create an Integration API whose backend is the existing internal Envoy address and expose a public
suffix such as `/integration`. Keep the AKS service `ClusterIP`.

Add:
- authentication policy
- rate limit
- request size limit
- optional IP allowlist
- correlation header forwarding
- no subscription key if OAuth/API-key policy is used instead

Do not expose the pod or ClusterIP directly to the Internet.
