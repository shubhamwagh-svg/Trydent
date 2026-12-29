"""Inbound authentication for the Parking AI API.

Supports either:
* the existing CFS.Admin RS256 JWT; or
* an internal service API key for YardOps-to-AI traffic.

Public health probes do not use this dependency.
"""
from __future__ import annotations

from functools import lru_cache
import hmac
from pathlib import Path
from typing import Any, Dict, Optional

import jwt
from fastapi import Header, HTTPException, status

try:
    from config import config
except ImportError:  # pragma: no cover
    from ..config import config


@lru_cache(maxsize=1)
def _public_key() -> str:
    path = Path(config.security.jwt_public_key_path)
    if not path.exists():
        raise RuntimeError(f"JWT public key not found at {path}")
    return path.read_text(encoding="utf-8")


def _csv_claim(claims: Dict[str, Any], name: str) -> set[str]:
    raw = claims.get(name, "")
    if isinstance(raw, list):
        return {str(x).strip() for x in raw if str(x).strip()}
    return {x.strip() for x in str(raw).split(",") if x.strip()}


def _enforce_deployment_scope(claims: Dict[str, Any], x_client_id: Optional[str], x_site_id: Optional[str]) -> None:
    """Prevent cross-client/site reads in a single-site Parking AI deployment."""
    if not config.tenant.configured:
        if config.runtime.environment.strip().lower() == "production":
            raise HTTPException(status_code=503, detail="Parking AI tenant/site scope is not configured")
        return

    expected_client = config.tenant.client_id
    expected_site = config.tenant.site_id
    auth_type = claims.get("auth_type")

    if auth_type == "service-key":
        if x_client_id != expected_client or x_site_id != expected_site:
            raise HTTPException(status_code=403, detail="Client/site scope does not match this Parking AI deployment")
        return

    client_ids = _csv_claim(claims, "client_ids")
    site_ids = _csv_claim(claims, "site_ids")
    if expected_client not in client_ids or expected_site not in site_ids:
        raise HTTPException(status_code=403, detail="Access token is not authorized for this Parking AI client/site")

    # Headers are optional for JWT callers, but if supplied they must agree.
    if x_client_id and x_client_id != expected_client:
        raise HTTPException(status_code=403, detail="X-Client-Id does not match this Parking AI deployment")
    if x_site_id and x_site_id != expected_site:
        raise HTTPException(status_code=403, detail="X-Site-Id does not match this Parking AI deployment")


def _permission_values(claims: Dict[str, Any]) -> set[str]:
    raw = claims.get("permission", [])
    if isinstance(raw, str):
        return {x.strip() for x in raw.split(",") if x.strip()}
    if isinstance(raw, list):
        return {str(x).strip() for x in raw if str(x).strip()}
    return set()


def authenticate_request(
    authorization: Optional[str] = Header(default=None, alias="Authorization"),
    x_service_key: Optional[str] = Header(default=None, alias="X-Service-Key"),
    x_client_id: Optional[str] = Header(default=None, alias="X-Client-Id"),
    x_site_id: Optional[str] = Header(default=None, alias="X-Site-Id"),
) -> Dict[str, Any]:
    """FastAPI dependency used by protected API routers/endpoints."""
    if not config.security.auth_enabled:
        return {"auth_type": "disabled", "sub": "local-dev"}

    if config.security.api_key_enabled and config.security.api_key:
        if x_service_key and hmac.compare_digest(x_service_key, config.security.api_key):
            claims = {"auth_type": "service-key", "sub": "internal-service"}
            _enforce_deployment_scope(claims, x_client_id, x_site_id)
            return claims

    if config.security.jwt_enabled and authorization:
        scheme, _, token = authorization.partition(" ")
        if scheme.lower() != "bearer" or not token:
            raise HTTPException(status_code=status.HTTP_401_UNAUTHORIZED, detail="Invalid Authorization header")
        try:
            claims = jwt.decode(
                token,
                _public_key(),
                algorithms=[config.security.jwt_algorithm],
                issuer=config.security.jwt_issuer,
                audience=config.security.jwt_audience,
                options={"require": ["exp", "sub"]},
            )
        except jwt.PyJWTError as exc:
            raise HTTPException(
                status_code=status.HTTP_401_UNAUTHORIZED,
                detail="Invalid or expired access token",
                headers={"WWW-Authenticate": "Bearer"},
            ) from exc
        required = config.security.required_permission.strip()
        if required and required not in _permission_values(claims):
            raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Required permission is missing")
        claims["auth_type"] = "jwt"
        _enforce_deployment_scope(claims, x_client_id, x_site_id)
        return claims

    raise HTTPException(
        status_code=status.HTTP_401_UNAUTHORIZED,
        detail="Authentication required",
        headers={"WWW-Authenticate": "Bearer"},
    )

def authorize_management_request(
    authorization: Optional[str] = Header(default=None, alias="Authorization"),
    x_service_key: Optional[str] = Header(default=None, alias="X-Service-Key"),
    x_client_id: Optional[str] = Header(default=None, alias="X-Client-Id"),
    x_site_id: Optional[str] = Header(default=None, alias="X-Site-Id"),
) -> Dict[str, Any]:
    """Authorize operational/admin endpoints such as forced source synchronization.

    Internal callers authenticated with the service key are trusted. JWT callers
    must additionally hold JWT_MANAGE_PERMISSION (default: site.manage).
    """
    claims = authenticate_request(authorization, x_service_key, x_client_id, x_site_id)
    if claims.get("auth_type") in {"service-key", "disabled"}:
        return claims
    permission = config.security.manage_permission.strip()
    if permission and permission not in _permission_values(claims):
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Management permission is missing")
    return claims

