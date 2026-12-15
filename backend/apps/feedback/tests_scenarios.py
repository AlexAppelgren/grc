"""Scenario stubs for feedback (FBK), a group of the SEB edition (docs/seb/SPEC.md section 9).

One test per `@integration` scenario in app.md (playbook 4.1, Appendix B).
Feedback is not built in Django: the tests that prove these scenarios are in
backend-dotnet/tests/ComplianceWatch.Tests/FeedbackTests.cs and carry the same IDs.
Each stub here stays skipped; never delete one without updating app.md.
The requirements coverage gate (scripts/requirements_coverage.py) fails
when a scenario here and a heading in app.md drift apart.

Prefixes hosted: FBK.
"""

from unittest import skip

from django.test import TestCase


class FeedbackScenarioTests(TestCase):
    """Scenario stubs for feedback, one method per @integration scenario."""

    @skip("pending: FBK-S1 (not built in Django; FeedbackTests.cs in backend-dotnet proves it)")
    def test_fbk_s1(self) -> None:
        """FBK-S1

        Anyone sends feedback and the audit row holds no text they wrote (FBK-01, FBK-04).
        """

    @skip("pending: FBK-S2 (not built in Django; FeedbackTests.cs in backend-dotnet proves it)")
    def test_fbk_s2(self) -> None:
        """FBK-S2

        The sender sees their own and nobody else's (FBK-02).
        """

    @skip("pending: FBK-S3 (not built in Django; FeedbackTests.cs in backend-dotnet proves it)")
    def test_fbk_s3(self) -> None:
        """FBK-S3

        The product team answers and a stale version is refused (FBK-03).
        """

    @skip("pending: FBK-S4 (not built in Django; FeedbackTests.cs in backend-dotnet proves it)")
    def test_fbk_s4(self) -> None:
        """FBK-S4

        An unknown category and an empty title are refused and store nothing (FBK-01, FBK-04).
        """

    @skip("pending: FBK-S5 (not built in Django; FeedbackTests.cs in backend-dotnet proves it)")
    def test_fbk_s5(self) -> None:
        """FBK-S5

        A person sends at most FEEDBACK_PER_HOUR in an hour (FBK-04).
        """
