
"use client";

import React, { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { environment } from "@/environments/environments";
import {
  User,
  useDeleteUserMutation,
  useGetallusersQuery,
} from "@/store/api/userApi";
import "./AdminUsersList.css";
import TopAdminMenu from "../../layouts/topmenu/admin/TopAdminMenu";
import Footer from "../../layouts/footer/footer";

const PAGE_SIZE = 15;
const API_BASE_URL = environment.endpoint;
const FALLBACK_AVATAR = "/images/user/user01.png";

function getUserId(user: User): string {
  return String(user._id ?? user.id ?? "");
}

function resolveApiBaseUrl(apiBaseUrl?: string | null): string {
  const raw =
    typeof apiBaseUrl === "string" && apiBaseUrl.trim()
      ? apiBaseUrl.trim()
      : process.env.NEXT_PUBLIC_API_URL || API_BASE_URL;
  return raw.replace(/\/+$/, "");
}

function resolveAvatarUrl(
  image?: string | null,
  apiBaseUrl?: string | null
): string {
  if (!image || !image.trim()) {
    return FALLBACK_AVATAR;
  }

  const trimmedImage = image.trim();
  if (/^(https?:\/\/|data:|blob:)/i.test(trimmedImage)) {
    return trimmedImage;
  }

  const baseUrl = resolveApiBaseUrl(apiBaseUrl);
  let normalizedPath = trimmedImage.replace(/\\/g, "/");

  // Strip Windows drive prefix (e.g. D:/) and leading slashes
  normalizedPath = normalizedPath.replace(/^[a-zA-Z]:\/+/, "").replace(/^\/+/, "");

  // Extract relative portion starting from `backend-nest/uploads/...` if present
  const backendUploadsIdx = normalizedPath.toLowerCase().indexOf("uploads/");
  if (backendUploadsIdx !== -1) {
    normalizedPath = normalizedPath.slice(backendUploadsIdx);
  } else {
    // Strip leading project folder or `src/` if present, then normalize `upload/` -> `uploads/`
    normalizedPath = normalizedPath.replace(/^src\//i, "");
    if (/^upload\//i.test(normalizedPath)) {
      normalizedPath = normalizedPath.replace(/^upload\//i, "uploads/");
    } else if (!/^uploads\//i.test(normalizedPath) && !/^backend-nest\/uploads\//i.test(normalizedPath)) {
      normalizedPath = `uploads/${normalizedPath}`;
    }
  }

  return `${baseUrl}/${normalizedPath}`;
}

export default function AdminUsersList() {
  const {
    data: users = [],
    isLoading,
    isError,
    error,
    refetch,
  } = useGetallusersQuery();

  const [deleteUser, { isLoading: isDeleting }] = useDeleteUserMutation();

  const [searchQuery, setSearchQuery] = useState("");
  const [filterRole, setFilterRole] = useState("all");
  const [currentPage, setCurrentPage] = useState(1);
  const [actionError, setActionError] = useState<string | null>(null);
  const [deletingId, setDeletingId] = useState<string | null>(null);

  const filteredUsers = useMemo(() => {
    const normalizedQuery = searchQuery.trim().toLowerCase();
    const normalizedRole = filterRole.trim().toLowerCase();

    return users.filter((user) => {
      const roleValue = (user.role || "None").toLowerCase();
      const matchesRole =
        normalizedRole === "all" || roleValue === normalizedRole;

      if (!matchesRole) return false;
      if (!normalizedQuery) return true;

      const ideMatch = (user.ide || "").toLowerCase().includes(normalizedQuery);
      const nameMatch = (user.fullName || "")
        .toLowerCase()
        .includes(normalizedQuery);
      const emailMatch = (user.email || "")
        .toLowerCase()
        .includes(normalizedQuery);

      return ideMatch || nameMatch || emailMatch;
    });
  }, [users, searchQuery, filterRole]);

  const totalPages = useMemo(() => {
    return Math.max(1, Math.ceil(filteredUsers.length / PAGE_SIZE));
  }, [filteredUsers.length]);

  useEffect(() => {
    if (currentPage > totalPages) {
      setCurrentPage(totalPages);
    }
  }, [currentPage, totalPages]);

  const paginatedUsers = useMemo(() => {
    const startIndex = (currentPage - 1) * PAGE_SIZE;
    return filteredUsers.slice(startIndex, startIndex + PAGE_SIZE);
  }, [filteredUsers, currentPage]);

  const changePage = (nextPage: number) => {
    const bounded = Math.min(Math.max(1, nextPage), totalPages);
    setCurrentPage(bounded);
  };

  const deleteUserRecord = async (user: User, fullName?: string | null) => {
    const userId = getUserId(user);
    if (!userId) return;

    const confirmed =
      typeof window === "undefined"
        ? true
        : window.confirm(
            `Are you sure you want to delete user "${fullName || user.email}"?`
          );

    if (!confirmed) return;

    setActionError(null);
    setDeletingId(userId);

    try {
      await deleteUser(userId).unwrap();
    } catch (err: any) {
      setActionError(
        err?.data?.message ||
          err?.message ||
          "Failed to delete user record."
      );
    } finally {
      setDeletingId(null);
    }
  };

  const queryErrorMessage = isError
    ? (error as { data?: { message?: string }; error?: string })?.data
        ?.message ||
      (error as { error?: string })?.error ||
      "Unable to load users from the backend service."
    : null;

  const displayedError = actionError || queryErrorMessage;

  return (
    <>
    <TopAdminMenu/>
    <div className="admin-dashboard-wrapper">
      <div className="overlay" />

      <div className="main-container animate-fade-in">
        <header className="dashboard-header">
          <h1 className="main-title">Users List - Administrator</h1>
          <p className="subtitle">
            RentControl Identity Matrix Management Console
          </p>
        </header>

        <section className="search-panel">
          <div className="search-grid">
            <div className="form-group flex-two">
              <label htmlFor="searchQuery">Global Parameter Search</label>
              <div className="input-with-icon">
                <span className="search-icon">🔍</span>
                <input
                  type="text"
                  id="searchQuery"
                  value={searchQuery}
                  onChange={(e) => {
                    setSearchQuery(e.target.value);
                    setCurrentPage(1);
                  }}
                  placeholder="Search by unique IDE identity token, email address or full name..."
                />
              </div>
            </div>

            <div className="form-group flex-one">
              <label htmlFor="roleFilter">Account Security Access Level</label>
              <select
                id="roleFilter"
                value={filterRole}
                onChange={(e) => {
                  setFilterRole(e.target.value);
                  setCurrentPage(1);
                }}
              >
                <option value="all">Display All Matrix Roles</option>
                <option value="admin">System Administrators</option>
                <option value="owner">Property Owners (Leasing Agents)</option>
                <option value="tenant">Tenants (Property Occupants)</option>
              </select>
            </div>
          </div>
           
        </section>

        {displayedError && (
          <div role="alert" className="error-banner">
            {displayedError}{" "}
            {isError && (
              <button
                type="button"
                onClick={() => refetch()}
                style={{ marginLeft: "0.75rem", textDecoration: "underline" }}
              >
                Retry
              </button>
            )}
          </div>
        )}
        
        <section className="table-scroll-container">
          
          <table className="modern-flex-table">
            <thead>
              <tr>
                <th scope="col">Profile Graphics</th>
                <th scope="col">Unique IDE Index</th>
                <th scope="col">Full Member Name</th>
                <th scope="col">Email Coordinate Address</th>
                <th scope="col">Assigned System Role</th>
                <th scope="col">Direct Voice Coordinates</th>
                <th scope="col">Administrative Control Actions</th>
              </tr>
            </thead>
            <tbody>
              {!isLoading &&
                paginatedUsers.map((user) => {
                  const userId = getUserId(user);
                  const roleClass = (user.role || "None").toLowerCase();

                  return (
                    
                    <tr key={userId || user.email}>
                      <td data-label="Profile Graphics">
                        <div className="cell-avatar-frame">
                          
                         
                          <img
                            src={resolveAvatarUrl(user.image)}
                            alt="User Identity Token Picture"
                            loading="lazy"
                            onError={(event) => {
                              if (
                                event.currentTarget.getAttribute("src") !==
                                FALLBACK_AVATAR
                              ) {
                                event.currentTarget.setAttribute(
                                  "src",
                                  FALLBACK_AVATAR
                                );
                              }
                            }}
                          />
                        </div>
                      </td>
                      <td
                        data-label="Unique IDE Index"
                        className="highlight-code-cell"
                      >
                        <code>{user.ide || "N/A"}</code>
                      </td>
                      <td
                        data-label="Full Member Name"
                        className="bold-text-cell"
                      >
                        {user.fullName || "N/A"}
                      </td>
                      <td
                        data-label="Email Coordinate Address"
                        className="email-text-cell"
                      >
                        {user.email}
                      </td>
                      <td data-label="Assigned System Role">
                        <span className={`role-badge ${roleClass}`}>
                          {user.role || "None"}
                        </span>
                      </td>
                      <td
                        data-label="Direct Voice Coordinates"
                        className="monospace-text-cell"
                      >
                        {user.phoneNumber || "Data Not Provided"}
                      </td>
                      <td data-label="Administrative Control Actions">
                        <div className="action-btn-group">
                          <Link
                            className="btn-action btn-edit"
                            href={`/admindashboard/adminprofile/${userId}`}
                          >
                            <span className="btn-icon">✏️</span> Edit
                          </Link>
                          <button
                            type="button"
                            className="btn-action btn-delete"
                            disabled={isDeleting && deletingId === userId}
                            onClick={() => deleteUserRecord(user, user.fullName)}
                          >
                            <span className="btn-icon">🗑️</span>{" "}
                            {isDeleting && deletingId === userId
                              ? "Deleting..."
                              : "Delete"}
                          </button>
                        </div>
                      </td>
                    </tr>
                  );
                })}

              {!isLoading && paginatedUsers.length === 0 && (
                <tr>
                  <td colSpan={7} className="no-records-fallback">
                    <div className="fallback-content">
                      <span className="fallback-icon">⚠️</span>
                      <p>
                        No recorded user records currently found matching the
                        selected criteria.
                      </p>
                    </div>
                  </td>
                </tr>
              )}

              {isLoading && (
                <tr>
                  <td colSpan={7} className="no-records-fallback">
                    <div className="loading-pulse-animation">
                      Synchronizing core identity tokens feed logs...
                    </div>
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </section>

        <footer className="pagination-container">
          <div className="pagination-controls-wrapper">
            <button
              className="btn-page"
              type="button"
              disabled={currentPage <= 1 || isLoading}
              onClick={() => changePage(currentPage - 1)}
            >
              ‹ Previous Partition
            </button>
            <span className="page-info-label">
              Display Sector <strong>{currentPage}</strong> of{" "}
              <strong>{totalPages}</strong>
            </span>
            <button
              className="btn-page"
              type="button"
              disabled={currentPage >= totalPages || isLoading}
              onClick={() => changePage(currentPage + 1)}
            >
              Next Partition ›
            </button>
          </div>
        </footer>
      </div>
    </div>
    <Footer/>
    </>
  );
}