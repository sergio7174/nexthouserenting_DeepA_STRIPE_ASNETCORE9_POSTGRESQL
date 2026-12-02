import React from "react";
import { fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";

import AdminUsersList from "./AdminUsersListComp";
import {
  useDeleteUserMutation,
  useGetallusersQuery,
} from "@/store/api/userApi";

vi.mock("@/store/api/userApi", () => ({
  useDeleteUserMutation: vi.fn(),
  useGetallusersQuery: vi.fn(),
}));

vi.mock("../../layouts/topmenu/admin/TopAdminMenu", () => ({
  default: () => null,
}));

vi.mock("../../layouts/footer/footer", () => ({
  default: () => null,
}));

vi.mock("next/link", () => ({
  default: ({ children, href, ...props }: React.ComponentProps<"a">) =>
    React.createElement("a", { ...props, href }, children),
}));

describe("AdminUsersList avatar rendering", () => {
  beforeEach(() => {
    vi.mocked(useGetallusersQuery).mockReturnValue({
      data: [
        {
          _id: "user-1",
          fullName: "Owner One",
          email: "owner@example.com",
          image: "/uploads/owner.png",
        },
        {
          _id: "user-2",
          fullName: "Tenant Two",
          email: "tenant@example.com",
          image: null,
        },
      ],
      isLoading: false,
      isError: false,
      error: undefined,
      refetch: vi.fn(),
    } as any);
    vi.mocked(useDeleteUserMutation).mockReturnValue([
      vi.fn(),
      { isLoading: false },
    ] as any);
  });

  it("renders normalized image URLs and falls back to an existing public avatar", () => {
    render(<AdminUsersList />);

    const images = screen.getAllByAltText(
      "User Identity Token Picture"
    ) as HTMLImageElement[];
    expect(images[0]).toHaveAttribute(
      "src",
      "http://localhost:3001/uploads/owner.png"
    );
    expect(images[1]).toHaveAttribute("src", "/images/user/user01.png");

    fireEvent.error(images[0]);
    expect(images[0]).toHaveAttribute("src", "/images/user/user01.png");
  });
});
