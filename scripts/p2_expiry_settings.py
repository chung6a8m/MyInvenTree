"""CI-only shortened session lifetime, never imported by production."""
from InvenTree.settings import *  # noqa: F403
SESSION_COOKIE_AGE = 5
SESSION_SAVE_EVERY_REQUEST = False
ACCOUNT_SESSION_REMEMBER = True
