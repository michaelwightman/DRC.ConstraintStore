﻿namespace ConstraintStore;

/// <summary>
/// Represents a store for managing constraints, such as reserving, confirming, and releasing resources
/// or keys associated with a specific domain, namespace, and stream.
/// </summary>
public interface IConstraintStore
{
        /// <summary>
        /// Attempts to reserve a specific key for a stream within the provided constraints.
        /// If the reservation is successful, the specified key will be held for the defined time-to-live (TTL) period.
        /// </summary>
        /// <param name="domain">The domain in which the stream resides.</param>
        /// <param name="ns">The namespace under which the stream is organized.</param>
        /// <param name="streamId">The unique identifier of the stream for which the key is being reserved.</param>
        /// <param name="keyName">The name of the key being reserved.</param>
        /// <param name="keyValue">The specific key value to be reserved for the stream and key name.</param>
        /// <param name="ttl">The time-to-live duration for the reservation, after which it will expire if not confirmed.</param>
        /// <returns>A task that represents the asynchronous operation. The task result is a boolean indicating whether the reservation was successful.</returns>
        Task<bool> TryReserve(string domain, string ns, string streamId, string keyName, string keyValue, TimeSpan ttl);

        /// <summary>
        /// Confirms the constraints associated with a specific stream and key name.
        /// This operation finalizes the reservation, ensuring the constraints are valid and remain allocated.
        /// </summary>
        /// <param name="domain">The domain in which the stream resides.</param>
        /// <param name="ns">The namespace under which the stream is organized.</param>
        /// <param name="streamId">The unique identifier of the stream whose constraints are being confirmed.</param>
        /// <param name="keyName">The name of key being confirmed for the specified stream.</param>
        /// <returns>A task representing the asynchronous confirmation operation.</returns>
        Task Confirm(string domain, string ns, string streamId, string keyName);

        /// <summary>
        /// Releases constraints associated with a specific stream and key name. This operation helps free
        /// up the reserved keys constrained by a particular stream and key name, allowing them to be reused
        /// or released when no longer necessary.
        /// </summary>
        /// <param name="domain">The domain in which the stream resides.</param>
        /// <param name="ns">The namespace under which the stream is organized.</param>
        /// <param name="streamId">The unique identifier of the stream for which constraints should be released.</param>
        /// <param name="keyName">The name of key to release for the specified stream.</param>
        /// <returns>A task that represents the asynchronous constraint release operation.</returns>
        Task Release(string domain, string ns, string streamId, string keyName);


        /// <summary>
        /// Releases all constraints associated with a specific stream. This operation is useful
        /// for freeing up any reserved resources or keys for the specified stream, ensuring they
        /// can be reused or released if they are no longer needed.
        /// </summary>
        /// <param name="domain">The domain associated with the stream.</param>
        /// <param name="ns">The namespace under which the stream is categorized.</param>
        /// <param name="streamId">The unique identifier of the stream whose constraints will be released.</param>
        /// <returns>A task that represents the asynchronous release operation.</returns>
        Task ReleaseAllForStream(string domain, string ns, string streamId);

        /// <summary>
        /// Removes expired or invalid constraints from the store to ensure that stale data does not
        /// persist unnecessarily. This is typically invoked as part of a maintenance process to clean up old
        /// or unused reservations or constraints.
        /// </summary>
        /// <returns>A task that represents the asynchronous clean-up operation.</returns>
        Task CleanUp();
}