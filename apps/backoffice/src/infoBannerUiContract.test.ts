import { readFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

const sourceRoot = fileURLToPath(new URL(".", import.meta.url));

function source(path: string) {
  return readFileSync(join(sourceRoot, path), "utf8");
}

describe("back-office information banner UI contract", () => {
  it("uses compact routine banners for visible feedback", () => {
    const compactBannerFiles = [
      "App.tsx",
      "modules/customers/Customer360Page.tsx",
      "modules/settings/ShowroomEnquiryQrSettings.tsx"
    ];

    for (const path of compactBannerFiles) {
      expect(source(path), `${path} must use the compact routine-info treatment`).toContain("operationalInfoAlert");
    }

  });
});
