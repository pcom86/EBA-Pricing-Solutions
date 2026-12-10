"""HTTP boundary for the GAP pricing engine.

Blazor is the intended sole client; every engine interaction crosses this
package as typed DTOs — never engine objects, paths, or raw frames.
"""

from pricing_api.app import create_app

__all__ = ["create_app"]
