import unittest
from fastapi import HTTPException

from config import config
from security.auth import authenticate_request, authorize_management_request


class TestSecurity(unittest.TestCase):
    def setUp(self):
        self.old = {
            "auth_enabled": config.security.auth_enabled,
            "api_key_enabled": config.security.api_key_enabled,
            "api_key": config.security.api_key,
            "jwt_enabled": config.security.jwt_enabled,
            "client_id": config.tenant.client_id,
            "site_id": config.tenant.site_id,
            "environment": config.runtime.environment,
        }
        config.security.auth_enabled = True
        config.security.api_key_enabled = True
        config.security.api_key = "unit-test-service-key-32-bytes-minimum"
        config.security.jwt_enabled = False
        config.tenant.client_id = "client-1"
        config.tenant.site_id = "site-1"
        config.runtime.environment = "Production"

    def tearDown(self):
        for key, value in self.old.items():
            target = config.security if key in {"auth_enabled", "api_key_enabled", "api_key", "jwt_enabled"} else (config.tenant if key in {"client_id", "site_id"} else config.runtime)
            setattr(target, key, value)

    def test_service_key_requires_matching_scope(self):
        with self.assertRaises(HTTPException) as ctx:
            authenticate_request(None, config.security.api_key, "wrong", "site-1")
        self.assertEqual(ctx.exception.status_code, 403)

    def test_service_key_authenticates_correct_scope(self):
        claims = authenticate_request(None, config.security.api_key, "client-1", "site-1")
        self.assertEqual(claims["auth_type"], "service-key")

    def test_management_allows_internal_service_key(self):
        claims = authorize_management_request(None, config.security.api_key, "client-1", "site-1")
        self.assertEqual(claims["sub"], "internal-service")

    def test_wrong_service_key_is_rejected(self):
        with self.assertRaises(HTTPException) as ctx:
            authenticate_request(None, "wrong-key", "client-1", "site-1")
        self.assertEqual(ctx.exception.status_code, 401)


if __name__ == "__main__":
    unittest.main()
