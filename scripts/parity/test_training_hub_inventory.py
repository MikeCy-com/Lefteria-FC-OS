import json
from pathlib import Path
import tempfile
import unittest

from training_hub_inventory import CONTRACT, EDGE, MIGRATIONS, PREVIEW, git, inventory, preview_flag


class InventoryTest(unittest.TestCase):
    def test_reads_pinned_objects_and_separates_contract_from_edge(self):
        with tempfile.TemporaryDirectory() as directory:
            repo = Path(directory)
            git(repo, "init", "-q")

            def write(path, content):
                target = repo / path
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_text(content)

            quiz = "/api/mobile/hub/player-quizzes/next"
            classroom = "/api/mobile/hub/player-classrooms"
            write(CONTRACT, json.dumps({"paths": {
                quiz: {"get": {}, "parameters": []}, "/api/health": {"get": {}}
            }}))
            write(EDGE, f"const entries = [['get', '{classroom}']];")
            write(PREVIEW, '  WebPush__Enabled: "false"\n  Payabl__Enabled: "${PAY:-false}"\n')
            write(MIGRATIONS + "Later.cs", '[Migration("002_Bind")] // ALTER TABLE hub.learners')
            write(MIGRATIONS + "Quiz.cs", '[Migration("001_Quiz")]')
            write(MIGRATIONS + "Other.cs", '[Migration("003_Other")]')
            git(repo, "add", ".")
            git(repo, "-c", "user.name=Test", "-c", "user.email=test@example.invalid",
                "commit", "-qm", "fixture")
            sha = git(repo, "rev-parse", "HEAD").strip()
            write(CONTRACT, "uncommitted invalid document")
            write(PREVIEW, "WebPush__Enabled: true")
            result = inventory(repo, sha)
            self.assertEqual(result["commit"], sha)
            self.assertEqual(result["openapi_operations"], ["GET " + quiz])
            self.assertEqual(result["preview_edge_literal_operations"], ["GET " + classroom])
            self.assertEqual([m["id"] for m in result["related_migrations"]], ["001_Quiz", "002_Bind"])
            self.assertEqual(result["preview_compose_flags"]["WebPush__Enabled"], "literal false")
            self.assertEqual(result["preview_compose_flags"]["Payabl__Enabled"], "default false")
            self.assertEqual(result["preview_compose_flags"]["LEFTERIA_AI_ENABLED"], "absent")

    def test_unknown_flag_expression_is_redacted(self):
        self.assertEqual(preview_flag("  Key: private-value", "Key"), "configured expression")


if __name__ == "__main__":
    unittest.main()
