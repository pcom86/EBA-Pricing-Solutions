"""Product registry: PRODUCTS (every Product instance, in display order), get(code), and
resolve(name) -> (product, variant) for tender-extraction names and aliases.

Importing the package imports every product module. Each imports products.base and
products.rules but never reads the registry while it is being built, so the resulting import
cycle is benign (audit S1, 2026-10-29)."""
from products.base import Product, FieldSpec, Variant  # noqa: F401

from products.gla import PRODUCT as GLA
from products.lsdb import PRODUCT as LSDB
from products.ci import PRODUCT as CI
from products.spouse_gla import PRODUCT as SPOUSE_GLA
from products.spouse_lsdb import PRODUCT as SPOUSE_LSDB
from products.fc import PRODUCT as FC
from products.gip import PRODUCT as GIP
from products.tip import PRODUCT as TIP
from products.terminal_illness import PRODUCT as TI
from products.accidental_death import PRODUCT as AD
from products.accidental_disability import PRODUCT as ADIS
from products.dismemberment import PRODUCT as DIS
from products.sc_income import PRODUCT as SCI
from products.education import PRODUCT as EDU
from products.extended_family import PRODUCT as EFC

PRODUCTS = [GLA, LSDB, CI, SPOUSE_GLA, SPOUSE_LSDB, FC, GIP, TIP, TI, AD, ADIS, DIS, SCI, EDU, EFC]
_BY_CODE = {p.code: p for p in PRODUCTS}

def get(code):
    return _BY_CODE.get(code)

_ALIASES = {
    "gla": ("GLA", None), "group life assurance": ("GLA", None),
    "lsdb": ("LSDB", None), "standalone lsdb": ("LSDB", "standalone"),
    "ci": ("CI", None), "critical illness": ("CI", None), "standalone ci": ("CI", "standalone"),
    "spouse - gla": ("Spouse - GLA", None), "spouse gla": ("Spouse - GLA", None), "spouses - gla": ("Spouse - GLA", None),
    "spouse - lsdb": ("Spouse - LSDB", None), "spouse lsdb": ("Spouse - LSDB", None), "spouses - lsdb": ("Spouse - LSDB", None),
    "fc": ("FC", None), "family cover": ("FC", None),
    "gip": ("GIP", None), "group income protection": ("GIP", None),
    "tip": ("TIP", None), "temporary income protection": ("TIP", None),
    "terminal illness cover": ("Terminal Illness Cover", None), "terminal illness": ("Terminal Illness Cover", None),
    "accidental death": ("Accidental Death", None),
    "accidental disability": ("Accidental Disability", None),
    "dismemberment": ("Dismemberment", None),
    "spouses & children's income cover": ("Spouses & Children's Income Cover", None),
    "s&c income cover": ("Spouses & Children's Income Cover", None),
    "s & c income cover": ("Spouses & Children's Income Cover", None),
    "educate a child": ("Education", "eac"), "education": ("Education", "eac"),
    "education guardian": ("Education", "guardian"),
    "extended family cover": ("Extended Family Cover", None), "ext fc": ("Extended Family Cover", None),
}

def resolve(name):
    if not name:
        return (None, None)
    key = str(name).strip().lower()
    if key in _ALIASES:
        code, variant = _ALIASES[key]
        return (get(code), variant)
    return (get(name), None)
