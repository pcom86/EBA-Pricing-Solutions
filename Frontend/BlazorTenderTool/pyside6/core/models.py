"""Core data types with no dependency on Qt, products, or Excel.
These are the vocabulary the whole app shares."""
from dataclasses import dataclass, field
from datetime import date
from typing import Optional


@dataclass
class Issue:
    """One validation finding. `area` is 'inputs' or a product code (e.g. 'GLA')."""
    area: str
    field: str
    index: int          # category index, or -1 for inputs / whole-product
    message: str
    severity: str = "error"   # 'error' | 'warn'


@dataclass
class SchemeInputs:
    """One quote's scheme sheet — the Combined Tech Tool's Main Menu, minus the product
    selection table (products are chosen on the Setup grid instead). Each quote owns its own
    SchemeInputs, so two quotes on the same scheme can differ in commission, fees, region,
    salary basis, etc. Field names are kept stable where they already existed so the importer,
    validation and CTR export keep working."""
    # -- Scheme Details --
    quote_type: str = "New Business"       # New Business / Renewal / ...
    quote_group: str = ""                  # admin grouping (e.g. GAP Core, JIGSAW, TSA)
    quote_number: int = 1
    doer: str = ""
    checker: str = ""
    scheme_name: str = ""
    effective_date_of_data: Optional[date] = None
    calc_date: Optional[date] = None       # valuation date; used for the age check
    commencement: Optional[date] = None
    intermediary: str = "Broker"           # Broker / Direct / ...
    broker: str = ""
    client_manager: str = ""
    branch: str = ""
    alexander_forbes_scheme: bool = False

    # -- Commission --
    commission_scale_country: str = "South Africa"   # "Country Scale" on the Main Menu
    pct_commission_applied: Optional[float] = 1.0
    initial_commission: bool = False
    collection_commission: bool = False
    collection_fee_pct_api: Optional[float] = None
    include_vat_on_commission: bool = False
    namibian_stamp_duty: bool = False

    # -- Fees --
    premium_frequency: str = "Monthly"     # Monthly / Annual / ...
    fee_structure: str = "Standard"
    gla_annual_rand_fee: Optional[float] = None
    gla_admin_fee_pct_api: Optional[float] = None

    # -- Rating selections --
    industry: str = ""                     # Industry (Primary)
    secondary_industry: str = ""           # Industry (Secondary)
    country: str = ""                      # Region (rating region); kept name for compatibility
    salary_definition: str = "Pensionable"
    pear_tgp_pct: Optional[float] = None
