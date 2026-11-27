"""Settings shared by every test.

Hypothesis runs without deadlines: pure Python examples take uneven time, and a deadline would
make the property tests flaky. ``HYPOTHESIS_PROFILE=thorough`` runs ten times the examples.
"""

import os

from hypothesis import settings

settings.register_profile("default", deadline=None)
settings.register_profile("thorough", deadline=None, max_examples=1_000)
settings.load_profile(os.environ.get("HYPOTHESIS_PROFILE", "default"))
