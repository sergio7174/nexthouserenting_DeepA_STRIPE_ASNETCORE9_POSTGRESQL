import { fireEvent, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";

import TopOwnerMenu from "./TopOwnerMenu";
import { renderWithProviders } from "../../../../test/test-utils";
import { setUser } from "../../../../store/slices/userSlice";

vi.mock("next/navigation", () => ({
  usePathname: () => "/owner/ownerdashboard",
  useRouter: () => ({ replace: vi.fn() }),
}));

describe("TopOwnerMenu", () => {
  beforeEach(() => {
    localStorage.clear();
  });

  it("resolves a leading-slash image path and falls back to initials if it fails", async () => {
    localStorage.setItem("userImage", "/uploads/owner.png");
    const { store } = renderWithProviders(<TopOwnerMenu />);
    store.dispatch(
      setUser({
        id: "owner-1",
        name: "Olivia Owner",
        email: "olivia@example.com",
        role: "Owner",
      })
    );

    const image = await screen.findByAltText("Owner");
    expect(image).toHaveAttribute(
      "src",
      "http://localhost:3001/uploads/owner.png"
    );

    fireEvent.error(image);
    expect(await screen.findByText("OO")).toBeInTheDocument();
  });
});
