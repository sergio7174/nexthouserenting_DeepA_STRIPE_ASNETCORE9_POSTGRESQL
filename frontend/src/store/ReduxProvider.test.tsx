import { render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { useAppSelector } from './hooks';
import ReduxProvider from './ReduxProvider';

function CurrentOwnerId() {
  const ownerId = useAppSelector((state) => state.user.id);
  return <span>{ownerId ?? 'no-owner-id'}</span>;
}

describe('ReduxProvider', () => {
  afterEach(() => {
    localStorage.clear();
  });

  it('restores the saved owner identity for App Router pages', async () => {
    localStorage.setItem('token', 'saved-token');
    localStorage.setItem('userId', 'owner-42');
    localStorage.setItem('userChoice', 'Owner');

    render(
      <ReduxProvider>
        <CurrentOwnerId />
      </ReduxProvider>
    );

    expect(await screen.findByText('owner-42')).toBeInTheDocument();
  });
});
